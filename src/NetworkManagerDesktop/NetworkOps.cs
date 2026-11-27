using System;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace NetworkManagerDesktop;

internal sealed record OperationResult(bool Success, string Details);
internal sealed record ProbeResult(ReachState State, string Details);

internal static class NetworkOps
{
    public static async Task<OperationResult> SetStaticAsync(string adapterId, IpProfile p)
    {
        var ni = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(x => x.Id == adapterId);
        if(ni==null) return new(false,"Адаптер більше не доступний.");
        var commands=new List<string[]>
        {
            new[]{"interface","ipv4","set","address",$"name={ni.Name}","source=static",$"address={p.Address}",$"mask={p.Mask}",p.Gateway.Length==0?"gateway=none":$"gateway={p.Gateway}"},
            p.Dns1.Length==0
                ? new[]{"interface","ipv4","set","dnsservers",$"name={ni.Name}","source=dhcp"}
                : new[]{"interface","ipv4","set","dnsservers",$"name={ni.Name}","source=static",$"address={p.Dns1}","register=primary","validate=no"}
        };
        if(p.Dns2.Length>0)
            commands.Add(new[]{"interface","ipv4","add","dnsservers",$"name={ni.Name}",$"address={p.Dns2}","index=2","validate=no"});
        foreach(var command in commands)
        {
            var (code,output)=await ExecuteAsync(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"netsh.exe"),command,17000,oem:true);
            // netsh returns a nonzero code (and a localized message) when DNS is already automatic.
            // That is harmless for the DNS reset step, so do not depend on the message language.
            bool dnsReset=command.Contains("dnsservers") && command.Contains("source=dhcp");
            if(code==-2||code==-1) return new(false,$"netsh не виконався (код {code}).\r\n{output}");
            if(code!=0&&!dnsReset) return new(false,$"netsh завершився з кодом {code}.\r\n{output}");
        }
        // Windows may need a moment (duplicate address detection) before the address is Preferred.
        NetworkSnapshot? state=null;
        for(int attempt=0;attempt<10;attempt++)
        {
            await Task.Delay(600);
            state=NetworkSnapshot.Read(adapterId);
            if(state?.IPv4==p.Address&&state.Mask==p.Mask)break;
        }
        if(state?.IPv4!=p.Address)
            return new(false,$"Після застосування Windows не підтвердила IPv4 {p.Address}. Поточна: {state?.IPv4??"немає"}.");
        if(state.Mask!=p.Mask)
            return new(false,$"Адресу застосовано, але маска відрізняється: очікувалась {p.Mask}, зараз {state.Mask}.");
        return new(true,$"Статичну адресу {p.Address} застосовано до {ni.Name}.");
    }

    public static async Task<OperationResult> EnableDhcpAsync(string adapterId)
    {
        var ni=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(x=>x.Id==adapterId);
        var index=ni?.GetIPProperties().GetIPv4Properties()?.Index ?? -1;
        if(index<0)return new(false,"Не вдалося отримати індекс мережевого адаптера.");

        // netsh updates the Windows IPv4 configuration (including the Advanced IPv4 UI).
        // Treat "already enabled" as informational, then STILL perform route cleanup.
        var netsh=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"netsh.exe");
        var (netshCode,netshOutput)=await ExecuteAsync(netsh,new[]{"interface","ipv4","set","address",
            $"name={ni!.Name}","source=dhcp"},14000,oem:true);
        // Do not parse locale-dependent netsh text. If DHCP is already on,
        // continue with the cleanup even when netsh reports a nonzero code.
        bool alreadyDhcp=NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(x=>x.Id==adapterId)?.GetIPProperties()
            .GetIPv4Properties()?.IsDhcpEnabled==true;
        if(netshCode!=0 && !alreadyDhcp)
            return new(false,$"Не вдалося перейти на DHCP через netsh (код {netshCode}).\r\n{netshOutput}");

        // All commands are restricted to the selected interface index. In particular,
        // never remove default routes belonging to other physical/virtual adapters.
        // A manually configured gateway is a persistent 0.0.0.0/0 route; enabling
        // DHCP alone can leave it behind in Advanced IPv4 settings.
        string script = """
            $ErrorActionPreference = 'Stop'
            [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
            $i = {INTERFACE_INDEX}

            Set-NetIPInterface -InterfaceIndex $i -AddressFamily IPv4 -Dhcp Enabled -ErrorAction Stop
            Get-NetIPAddress -InterfaceIndex $i -AddressFamily IPv4 -ErrorAction SilentlyContinue |
                Where-Object { $_.PrefixOrigin -eq 'Manual' } |
                Remove-NetIPAddress -Confirm:$false -ErrorAction Stop

            # Remove only administrator-configured IPv4 default gateways for THIS interface.
            # DHCP-provided default routes (Protocol=Dhcp) must NOT be removed.
            foreach ($store in @('PersistentStore', 'ActiveStore')) {
                $manualRoutes = @(Get-NetRoute -InterfaceIndex $i -AddressFamily IPv4 `
                    -DestinationPrefix '0.0.0.0/0' -PolicyStore $store -ErrorAction SilentlyContinue |
                    Where-Object { $_.Protocol -eq 'NetMgmt' -and $_.NextHop -ne '0.0.0.0' })
                foreach ($route in $manualRoutes) {
                    Remove-NetRoute -InterfaceIndex $i -AddressFamily IPv4 `
                        -DestinationPrefix '0.0.0.0/0' -NextHop $route.NextHop `
                        -PolicyStore $store -Confirm:$false -ErrorAction Stop
                }
            }

            # Reset DNS source for selected interface; assigned DNS values may later
            # reappear from DHCP, which is normal and not a manual configuration.
            Set-DnsClientServerAddress -InterfaceIndex $i -ResetServerAddresses -ErrorAction Stop
            $state = Get-NetIPInterface -InterfaceIndex $i -AddressFamily IPv4 -ErrorAction Stop
            $manualIp = @(Get-NetIPAddress -InterfaceIndex $i -AddressFamily IPv4 `
                -ErrorAction SilentlyContinue | Where-Object PrefixOrigin -eq 'Manual')
            $staleRoutes = @(
                foreach ($store in @('PersistentStore', 'ActiveStore')) {
                    Get-NetRoute -InterfaceIndex $i -AddressFamily IPv4 `
                        -DestinationPrefix '0.0.0.0/0' -PolicyStore $store -ErrorAction SilentlyContinue |
                        Where-Object { $_.Protocol -eq 'NetMgmt' -and $_.NextHop -ne '0.0.0.0' }
                }
            )
            if ($state.Dhcp -ne 'Enabled') { throw 'DHCP залишився вимкненим.' }
            if ($manualIp.Count -gt 0) { throw 'Після DHCP залишилися ручні IPv4-адреси.' }
            if ($staleRoutes.Count -gt 0) { throw 'Після DHCP залишився ручний шлюз IPv4.' }
            Write-Output 'DHCP ввімкнено. Ручні IPv4, статичні шлюзи та ручні DNS очищено.'
            """.Replace("{INTERFACE_INDEX}",index.ToString(CultureInfo.InvariantCulture));

        var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
        var args=new[]{"-NoLogo","-NoProfile","-NonInteractive","-Command",script};
        var (code,output)=await ExecuteAsync(path,args,26000);
        if(code!=0)return new(false,$"Не вдалося повністю перейти на DHCP (код {code}).\r\n{output}\r\nПеревір IPv4 → Додатково → Шлюзи для вибраного адаптера.");

        await Task.Delay(750);
        var updated=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(x=>x.Id==adapterId);
        bool isDhcp=updated?.GetIPProperties().GetIPv4Properties()?.IsDhcpEnabled==true;
        bool hasManual=updated?.GetIPProperties().UnicastAddresses.Any(a=>
            a.Address.AddressFamily==AddressFamily.InterNetwork&&a.PrefixOrigin==PrefixOrigin.Manual)==true;
        if(!isDhcp || hasManual)
            return new(false,$"DHCP не підтверджено: прапорець DHCP={isDhcp}; ручна IPv4={hasManual}.\r\n{output}");
        return new(true,"DHCP увімкнено; залишкові ручні шлюзи, IPv4 та DNS перевірено. Отримання адреси залежить від доступності DHCP-сервера.");
    }

    public static async Task<ProbeResult> ProbeAsync(string address,string method)
    {
        if(!IPAddress.TryParse(address,out var ip)||ip.AddressFamily!=AddressFamily.InterNetwork)
            return new(ReachState.Unreachable,"Немає коректної IPv4-адреси для перевірки.");
        if(method=="ping")
        {
            try
            {
                using var p=new Ping();
                var response=await p.SendPingAsync(ip,2300);
                return response.Status==IPStatus.Success
                    ? new(ReachState.Reachable,$"Ping {address}: відповідь за {response.RoundtripTime} мс.")
                    : new(ReachState.Unreachable,$"Ping {address}: {response.Status}. ICMP може бути заблокований навіть для доступного вузла.");
            }
            catch(Exception ex){return new(ReachState.Unreachable,$"Ping {address}: {ex.Message}");}
        }
        var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"tracert.exe");
        var (code,route)=await ExecuteAsync(exe,new[]{"-d","-w","650","-h","12",address},28000,oem:true);
        // tracert success does not prove target accessibility. A separate Ping establishes ICMP status.
        ProbeResult after=await ProbeAsync(address,"ping");
        var header=$"Tracert до {address} (код завершення {code}).\r\n\r\n";
        var details=header+route+"\r\n\r\nДодаткова перевірка ICMP: "+after.Details;
        if(code==-2) details="Tracert перевищив час очікування.\r\n"+details;
        return new(after.State==ReachState.Reachable?ReachState.Reachable:ReachState.Unreachable,details);
    }

    // netsh/tracert print in the console OEM code page; decoding as UTF-8 garbles Cyrillic.
    private static Encoding OemEncoding()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        }
        catch{return Encoding.UTF8;}
    }

    private static async Task<(int, string)> ExecuteAsync(string exe,IEnumerable<string> args,int timeoutMs,bool oem=false)
    {
        using var process=new Process();
        process.StartInfo.FileName=exe;
        process.StartInfo.UseShellExecute=false;
        process.StartInfo.CreateNoWindow=true;
        process.StartInfo.RedirectStandardOutput=true;
        process.StartInfo.RedirectStandardError=true;
        var encoding=oem?OemEncoding():Encoding.UTF8;
        process.StartInfo.StandardOutputEncoding=encoding;
        process.StartInfo.StandardErrorEncoding=encoding;
        foreach(var arg in args)process.StartInfo.ArgumentList.Add(arg);
        try
        {
            process.Start();
            Task<string> stdout=process.StandardOutput.ReadToEndAsync();
            Task<string> stderr=process.StandardError.ReadToEndAsync();
            using var cts=new CancellationTokenSource(timeoutMs);
            try{await process.WaitForExitAsync(cts.Token);}
            catch(OperationCanceledException)
            {
                try{process.Kill(entireProcessTree:true);}catch{}
                return(-2,(await stdout)+"\r\n"+(await stderr)+"\r\nПеревищено час очікування.");
            }
            return(process.ExitCode,((await stdout)+"\r\n"+(await stderr)).Trim());
        }
        catch(Exception ex) { return(-1,ex.Message); }
    }
}
