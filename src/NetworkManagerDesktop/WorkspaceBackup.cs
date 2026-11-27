using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace NetworkManagerDesktop;

// Export/import DATA, never executable code or secrets. Import is staged and
// validated before choosing the imported folder as the live workspace.
internal static class WorkspaceBackup
{
    private const long MaxUnpacked = 500L*1024*1024;
    private static bool Included(string relative)
    {
        string path=relative.Replace('\\','/');
        if(path.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase)||
            path.Equals("workspace-location.json",StringComparison.OrdinalIgnoreCase))return false;
        return path.Equals("profiles.json",StringComparison.OrdinalIgnoreCase) ||
            path.Equals("groups.json",StringComparison.OrdinalIgnoreCase) ||
            path.Equals("settings.json",StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("Data/",StringComparison.OrdinalIgnoreCase);
    }
    public static void Create(string root,string archive)
    {
        if(!ProfileWorkspace.IsValidJsonFile(Path.Combine(root,"profiles.json")))
            throw new InvalidDataException("Профілі пошкоджені. Виправ базу перед експортом.");
        var files=Directory.GetFiles(root,"*",SearchOption.AllDirectories)
            .Where(p=>Included(Path.GetRelativePath(root,p)))
            .Where(p=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0)
            .ToArray();
        long bytes=files.Sum(p=>new FileInfo(p).Length);
        if(bytes>MaxUnpacked)throw new InvalidDataException("Робоча база перевищує ліміт архіву 500 МБ.");
        var target=Path.GetFullPath(archive);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary=target+".tmp";
        try
        {
            using(var file=File.Create(temporary))
            using(var zip=new ZipArchive(file,ZipArchiveMode.Create))
            foreach(var path in files)
                zip.CreateEntryFromFile(path,Path.GetRelativePath(root,path).Replace('\\','/'),CompressionLevel.Optimal);
            File.Move(temporary,target,true);
        }
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    public static void RestoreToEmpty(string archive,string destination)
    {
        destination=Path.GetFullPath(destination);
        if(Directory.Exists(destination)&&Directory.EnumerateFileSystemEntries(destination).Any())
            throw new InvalidOperationException("Папка відновлення повинна бути порожньою.");
        string staging=Path.Combine(Path.GetTempPath(),"NMD-Restore-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            using(var zip=ZipFile.OpenRead(archive))
            {
                if(zip.Entries.Count>10000)throw new InvalidDataException("Забагато файлів у ZIP.");
                long sum=0;
                foreach(var entry in zip.Entries)
                {
                    string name=entry.FullName.Replace('\\','/');
                    if(name.Length==0||name.EndsWith('/'))continue;
                    if(!Included(name)||name.StartsWith('/')||name.Contains(':')||
                        name.Split('/').Any(x=>x==".."||x=="."||x.Length==0))
                        throw new InvalidDataException("Архів містить небезпечний або сторонній файл: "+name);
                    sum+=entry.Length;
                    if(sum>MaxUnpacked)throw new InvalidDataException("Архів перевищує ліміт 500 МБ.");
                    var output=Path.GetFullPath(Path.Combine(staging,name));
                    if(!output.StartsWith(staging+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Некоректний шлях в архіві.");
                    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                    entry.ExtractToFile(output,false);
                }
            }
            string profiles=Path.Combine(staging,"profiles.json");
            if(!ProfileWorkspace.IsValidJsonFile(profiles))
                throw new InvalidDataException("Архів не містить придатного profiles.json.");
            using(var doc=JsonDocument.Parse(File.ReadAllText(profiles)))
                if(doc.RootElement.ValueKind!=JsonValueKind.Array)
                    throw new InvalidDataException("profiles.json має бути списком профілів.");
            var groups=Path.Combine(staging,"groups.json");
            if(File.Exists(groups))
                using(var doc=JsonDocument.Parse(File.ReadAllText(groups)))
                    if(doc.RootElement.ValueKind!=JsonValueKind.Array)
                        throw new InvalidDataException("groups.json має бути списком груп.");
            Directory.CreateDirectory(destination);
            // Destination was empty when validated; original workspace stays intact.
            foreach(var file in Directory.GetFiles(staging,"*",SearchOption.AllDirectories))
            {
                var to=Path.Combine(destination,Path.GetRelativePath(staging,file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Move(file,to);
            }
        }
        finally{try{Directory.Delete(staging,true);}catch(IOException){}}
    }
}
