using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace NetworkManagerDesktop;

// Portable storage: all data lives in "NetworkManagerData" next to the EXE, so the program folder can be
// copied or backed up as a whole. If that folder is not writable the old per-user folder is used instead.
internal static class DataLocation
{
    // Legacy per-user location (versions up to 2.3.0); kept as migration source and as a fallback.
    public static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NetworkManagerDesktop");
    private static string LegacyPointer=>Path.Combine(Home,"workspace-location.json");
    private static string? cached;

    public static string Load()
    {
        if(cached!=null)return cached;
        string portable=PortablePath();
        try
        {
            Directory.CreateDirectory(portable);
            string probe=Path.Combine(portable,".write-test");
            File.WriteAllText(probe,"ok");File.Delete(probe);
            MigrateLegacyData(portable);
            return cached=portable;
        }
        catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException)
        {
            return cached=Home; // program folder is read-only
        }
    }
    private static string PortablePath()
    {
        string? exe=Environment.ProcessPath;
        string dir=string.IsNullOrEmpty(exe)?AppContext.BaseDirectory:(Path.GetDirectoryName(exe)??AppContext.BaseDirectory);
        return Path.Combine(dir,"NetworkManagerData");
    }
    private static string LegacyDataFolder()
    {
        try
        {
            if(File.Exists(LegacyPointer))
            {
                string? path=JsonSerializer.Deserialize<string>(File.ReadAllText(LegacyPointer));
                if(!string.IsNullOrWhiteSpace(path)&&Directory.Exists(path))return Path.GetFullPath(path);
            }
        }
        catch{}
        return Home;
    }
    // One-time copy of existing profiles/history into the portable folder. The old folder is never modified or deleted.
    private static void MigrateLegacyData(string target)
    {
        try
        {
            if(File.Exists(Path.Combine(target,"profiles.json")))return;
            string source=LegacyDataFolder();
            if(!Directory.Exists(source)||string.Equals(Path.GetFullPath(source),Path.GetFullPath(target),StringComparison.OrdinalIgnoreCase))return;
            if(!File.Exists(Path.Combine(source,"profiles.json")))return;
            foreach(var file in Directory.GetFiles(source,"*",SearchOption.AllDirectories))
            {
                string relative=Path.GetRelativePath(source,file);
                if(relative.Equals("workspace-location.json",StringComparison.OrdinalIgnoreCase)||
                   relative.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase))continue;
                string destination=Path.Combine(target,relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                if(!File.Exists(destination))File.Copy(file,destination,false);
            }
        }
        catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException){}
    }
}

internal sealed class DiscoveredDevice
{
    public string IPv4 {get;set;}="";
    public string Mac {get;set;}="";
    public string Hostname {get;set;}="";
    public string Vendor {get;set;}="";
    public string CustomName {get;set;}="";
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Group {get;set;}="";
    public string DeviceType {get;set;}="auto";
    public string ManagementUrl {get;set;}="";
    public string Notes {get;set;}="";
    public bool Favorite {get;set;}
    public bool Ping {get;set;}
    public double? PingMs {get;set;}
    public List<int> Ports {get;set;}=new();
    public DateTime SeenUtc {get;set;}=DateTime.UtcNow;
    public string DisplayName=>!string.IsNullOrWhiteSpace(CustomName)?CustomName:!string.IsNullOrWhiteSpace(Hostname)?Hostname:"—";
}
internal sealed class ScanRecord
{
    // Explicit ownership prevents records from being shown in another profile,
    // even if somebody copies JSON files between workspace directories.
    // Older records have an empty ProfileId and belong to their containing folder.
    public string ProfileId {get;set;}="";
    public string ProfileName {get;set;}="";
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public DateTime StartedUtc {get;set;}=DateTime.UtcNow;
    public DateTime EndedUtc {get;set;}=DateTime.UtcNow;
    public string AdapterId {get;set;}="";
    public string AdapterName {get;set;}="";
    public string RangeStart {get;set;}="";
    public string RangeEnd {get;set;}="";
    public string Mode {get;set;}="Швидке";
    public string Status {get;set;}="Завершено";
    public List<DiscoveredDevice> Devices {get;set;}=new();
}
internal sealed class ScannerOptions
{
    public bool Advanced {get;set;}
    public bool Ping {get;set;}=true;
    public bool Hostnames {get;set;}=true;
    public bool Mac {get;set;}=true;
    public bool Vendor {get;set;}=true;
    public string Ports {get;set;}="22,23,80,443,445,3389,8080,8291,8443";
    public int TimeoutMs {get;set;}=600;
    public int Workers {get;set;}=24;
    public string From {get;set;}="";
    public string To {get;set;}="";
    public Dictionary<string,ScannerPreset> Presets {get;set;}=new(StringComparer.OrdinalIgnoreCase);
}
internal sealed class ScannerPreset
{
    public bool Ping {get;set;}=true;
    public bool Hostnames {get;set;}=true;
    public bool Mac {get;set;}=true;
    public bool Vendor {get;set;}=true;
    public string Ports {get;set;}="22,80,443";
    public int TimeoutMs {get;set;}=600;
    public int Workers {get;set;}=24;
}

internal sealed class ProfileWorkspace
{
    public string Root {get;}
    public string ProfileId {get;}
    public string DirectoryPath=>Path.Combine(Root,"Data","Profiles",ProfileId);
    public string ScanFolder=>Path.Combine(DirectoryPath,"Scans");
    private string DevicesFile=>Path.Combine(DirectoryPath,"devices.json");
    private string OptionsFile=>Path.Combine(DirectoryPath,"scanner-settings.json");
    public ProfileWorkspace(string root,string profileId)
    {
        Root=root;ProfileId=profileId;
        if(!Regex.IsMatch(profileId,@"^[a-zA-Z0-9_-]{1,80}$"))throw new ArgumentException("Invalid profile id");
    }
    public static T Read<T>(string path,T fallback)
    {
        if(!File.Exists(path)&&!File.Exists(path+".bak"))return fallback;
        try
        {
            if(File.Exists(path))
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path,Encoding.UTF8))??fallback;
        }
        catch(Exception ex) when(ex is JsonException||ex is IOException||ex is UnauthorizedAccessException||ex is NotSupportedException)
        {
            // Keep the damaged file for diagnostics instead of letting the next save silently overwrite it.
            try{File.Copy(path,path+".corrupt-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"),true);}catch{}
        }
        // Main file missing or damaged: restore from the last known-good backup.
        try
        {
            if(File.Exists(path+".bak"))
            {
                var restored=JsonSerializer.Deserialize<T>(File.ReadAllText(path+".bak",Encoding.UTF8));
                if(restored!=null)return restored;
            }
        }
        catch{}
        return fallback;
    }
    public static void Write<T>(string path,T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp=path+".tmp";
        File.WriteAllText(tmp,JsonSerializer.Serialize(value,new JsonSerializerOptions{WriteIndented=true}),new UTF8Encoding(false));
        if(IsValidJsonFile(path))File.Copy(path,path+".bak",true);
        File.Move(tmp,path,true);
    }
    internal static bool IsValidJsonFile(string path)
    {
        if(!File.Exists(path))return false;
        try
        {
            if(new FileInfo(path).Length==0)return false;
            using var document=JsonDocument.Parse(File.ReadAllText(path,Encoding.UTF8));
            return document.RootElement.ValueKind is JsonValueKind.Array or JsonValueKind.Object;
        }
        catch(JsonException){return false;}
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    public List<DiscoveredDevice> Devices()=>Read(DevicesFile,new List<DiscoveredDevice>());
    public void SaveDevices(List<DiscoveredDevice> devices)=>Write(DevicesFile,devices);
    public ScannerOptions Options()=>Read(OptionsFile,new ScannerOptions());
    public void SaveOptions(ScannerOptions o)=>Write(OptionsFile,o);
    public void SaveScan(ScanRecord scan)
    {
        scan.ProfileId=ProfileId; // Never trust an ID supplied by a caller.
        Directory.CreateDirectory(ScanFolder);
        Write(Path.Combine(ScanFolder,scan.Id+".json"),scan);
    }
    public List<ScanRecord> Scans()
    {
        if(!Directory.Exists(ScanFolder))return new();
        return Directory.GetFiles(ScanFolder,"*.json")
            .Select(x=>Read<ScanRecord?>(x,null)).Where(x=>x!=null)
            .Select(x=>x!)
            .Where(x=>string.IsNullOrWhiteSpace(x.ProfileId) ||
                string.Equals(x.ProfileId,ProfileId,StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x=>x.StartedUtc).ToList();
    }
    public void DeleteScan(string id)
    {
        if(Guid.TryParseExact(id,"N",out _))
        {
            var file=Path.Combine(ScanFolder,id+".json");
            if(File.Exists(file))File.Delete(file);
        }
    }
    public void Archive(string profileName)
    {
        var target=Path.Combine(Root,"Data","ArchivedProfiles",ProfileId);
        if(Directory.Exists(DirectoryPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if(Directory.Exists(target))throw new IOException("Архів цього профілю вже існує.");
            Directory.Move(DirectoryPath,target);
        }
    }
}

internal sealed class OuiDatabase
{
    // No network access: the vendor database is only ever loaded from a local file (see ImportFile).
    private readonly string sourceFile;
    private Dictionary<string,string> names = new(StringComparer.OrdinalIgnoreCase);
    public string FilePath { get; }
    public int Count => names.Count;
    public string SourceName
    {
        get
        {
            try
            {
                return File.Exists(sourceFile) ? File.ReadAllText(sourceFile).Trim() : "Локальна база";
            }
            catch { return "Локальна база"; }
        }
    }

    public OuiDatabase(string root)
    {
        FilePath = Path.Combine(root, "Data", "oui.csv");
        sourceFile = Path.Combine(root, "Data", "oui.source.txt");
        Reload();
    }

    // Read the official IEEE MA-L CSV and normalized CSV we produce from Nmap.
    // Invalid rows are ignored; imports are accepted only after full validation.
    private static Dictionary<string,string> ParseOuiCsv(string input)
    {
        var result = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (string rawLine in input.Split('\n'))
        {
            string line = rawLine.TrimEnd('\r');
            // MA-L,001122,"Vendor" (also accepts quoted registry/prefix).
            var match = Regex.Match(line,
                @"^\s*(?:""?MA-L""?\s*,\s*)?""?([0-9A-Fa-f]{6})""?\s*,\s*(?:""((?:[^""]|"""")*)""|([^,\r\n]+))",
                RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            string vendor = (match.Groups[2].Success ? match.Groups[2].Value.Replace("\"\"", "\"") : match.Groups[3].Value).Trim();
            if (vendor.Length is > 0 and <= 500)
                result[match.Groups[1].Value.ToUpperInvariant()] = vendor;
        }
        return result;
    }

    // Nmap list: "001122 Vendor name". Convert to a shared CSV representation.
    private static Dictionary<string,string> ParseNmap(string input)
    {
        var result = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (string rawLine in input.Split('\n'))
        {
            var match = Regex.Match(rawLine.TrimEnd('\r'), @"^([0-9A-Fa-f]{6})[ \t]+(.+?)\s*$", RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            string vendor = match.Groups[2].Value.Trim();
            if (vendor.Length is > 0 and <= 500)
                result[match.Groups[1].Value.ToUpperInvariant()] = vendor;
        }
        return result;
    }

    private static string AsCsv(Dictionary<string,string> entries)
    {
        var builder = new StringBuilder(entries.Count * 35);
        builder.AppendLine("Registry,Assignment,Organization Name,Organization Address");
        foreach (var entry in entries.OrderBy(x => x.Key, StringComparer.Ordinal))
            builder.Append("MA-L,").Append(entry.Key).Append(",\"")
                .Append(entry.Value.Replace("\"", "\"\"")).AppendLine("\",");
        return builder.ToString();
    }

    public void Reload()
    {
        if (!File.Exists(FilePath))
        {
            names = new(StringComparer.OrdinalIgnoreCase);
            return;
        }
        // Keep the previous in-memory database if the file has been corrupted.
        try { names = ParseOuiCsv(File.ReadAllText(FilePath, Encoding.UTF8)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public string Lookup(string mac)
    {
        string normalized = new(mac.Where(Uri.IsHexDigit).Select(char.ToUpperInvariant).ToArray());
        if (normalized.Length < 6) return "—";
        try
        {
            if ((Convert.ToByte(normalized[..2], 16) & 2) != 0)
                return "Приватна / рандомізована MAC";
        }
        catch { return "—"; }
        return names.TryGetValue(normalized[..6], out var vendor) ? vendor : "—";
    }

    private void Commit(string content, Dictionary<string,string> parsed, string source)
    {
        // Never replace a valid database with an empty / truncated response.
        if (parsed.Count < 10000)
            throw new InvalidDataException($"База виробників містить лише {parsed.Count:N0} коректних записів. Оновлення скасовано.");
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temp = FilePath + ".tmp";
        try
        {
            File.WriteAllText(temp, content, new UTF8Encoding(false));
            if(File.Exists(FilePath))
            {
                try
                {
                    var old=new FileInfo(FilePath);
                    if(old.Length>100_000&&old.Length<25L*1024*1024 &&
                        ParseOuiCsv(File.ReadAllText(FilePath,Encoding.UTF8)).Count>=10000)
                        File.Copy(FilePath,FilePath+".bak",true);
                }
                catch(IOException){/* A backup failure must not execute any downloaded code. */}
                catch(UnauthorizedAccessException){ }
            }
            File.Move(temp, FilePath, true);
            names = parsed;
            try { File.WriteAllText(sourceFile, source, new UTF8Encoding(false)); }
            catch (IOException) { /* metadata is optional */ }
            catch (UnauthorizedAccessException) { /* metadata is optional */ }
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
        }
    }

    public int ImportFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > 25L * 1024 * 1024 || info.Length < 100_000)
            throw new InvalidDataException("Файл бази виробників відсутній або має неприйнятний розмір.");
        string content = File.ReadAllText(path, Encoding.UTF8);
        var ieee = ParseOuiCsv(content);
        var nmap = ParseNmap(content);
        if (ieee.Count >= nmap.Count)
            Commit(content, ieee, "Локальний IEEE CSV (імпорт)");
        else
            Commit(AsCsv(nmap), nmap, "Локальний список Nmap (імпорт)");
        return Count;
    }
}
