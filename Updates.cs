using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MSI_ASUS_RGB_Bridge
{
    internal sealed class Updates
    {
        const string Repo="soulofswords/mystic-light-to-armoury-crate-and-vice-versa";
        const int Limit=16*1024*1024;
        internal const string App="RGB Bridge.exe";
        internal static readonly string[] Files={
            @"bin\x86\CrossBrand\LightingWorker.exe", @"bin\x86\CrossBrand\CrossBrand.exe",
            @"bin\x86\Release\MSI_ASUS_RGB_Bridge.exe", "Armoury Crate to All MSI.bat",
            "Armoury Crate to MSI GPU.bat","Check Aura Color.bat","List MSI Devices.bat",
            "MSI Center to All Aura.bat","Start MSI to ASUS.bat","LICENSE","START HERE.txt",App
        };
        internal static readonly Version Current=new Version(typeof(Updates).Assembly.GetName().Version.ToString(3));
        public Version Version {get; private set;}
        string url, digest;
        int size;
        string Folder {get {return "Mystic-Light-Armoury-Crate-v"+Version;}}
        public sealed class Asset
        {
            public string name {get;set;}
            public string digest {get;set;}
            public int size {get;set;}
        }
        public sealed class Release
        {
            public string tag_name {get;set;}
            public bool prerelease {get;set;}
            public bool draft {get;set;}
            public Asset[] assets {get;set;}
        }

        internal static Updates Parse(string json,Version installed)
        {
            var r=new JavaScriptSerializer().Deserialize<Release>(json);
            Version v;
            if(r==null || r.draft || r.prerelease ||
                !Regex.IsMatch(r.tag_name??"", @"\Av[0-9]+\.[0-9]+\.[0-9]+\z") ||
                !Version.TryParse(r.tag_name.Substring(1),out v))
                throw new InvalidDataException("No stable release information.");
            if(v<=installed) return null;
            var update=new Updates { Version=v };
            string file=update.Folder+".zip";
            var asset=r.assets?.SingleOrDefault(a=>a.name==file);
            if(asset==null || asset.size<=0 || asset.size>Limit ||
                !Regex.IsMatch(asset.digest??"",@"\Asha256:[0-9a-fA-F]{64}\z"))
                throw new InvalidDataException("Release package or checksum missing.");
            update.url="https://github.com/"+Repo+"/releases/download/v"+v+"/"+file;
            update.digest=asset.digest.Substring(7);
            update.size=asset.size;
            return update;
        }

        static HttpClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var client=new HttpClient {Timeout=TimeSpan.FromSeconds(45),MaxResponseContentBufferSize=Limit};
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MysticAuraBridge/"+Current);
            return client;
        }

        internal static Updates Check()
        {
            using(var client=Client())
                return Parse(client.GetStringAsync("https://api.github.com/repos/"+Repo+"/releases/latest")
                    .GetAwaiter().GetResult(),Current);
        }

        internal Dictionary<string,byte[]> Download()
        {
            using(var client=Client())
                return Verify(client.GetByteArrayAsync(url).GetAwaiter().GetResult());
        }

        internal Dictionary<string,byte[]> Verify(byte[] zip)
        {
            using(var sha=SHA256.Create())
                if(zip.Length!=size || !string.Equals(BitConverter.ToString(sha.ComputeHash(zip)).Replace("-",""),
                    digest,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("ZIP checksum mismatch.");
            var data=new Dictionary<string,byte[]>();
            using(var archive=new ZipArchive(new MemoryStream(zip),ZipArchiveMode.Read))
            {
                long remaining=Limit*2;
                // Never use an archive-supplied path as a filesystem destination.
                foreach(string name in Files)
                {
                    var entry=archive.GetEntry(Folder+"/"+name.Replace('\\','/'));
                    if(entry==null || entry.Length<=0 || (remaining-=entry.Length)<0)
                        throw new InvalidDataException("Missing or invalid file: "+name);
                    var bytes=new byte[(int)entry.Length];
                    using(var input=entry.Open())
                    {
                        for(int i=0;i<bytes.Length;)
                        {
                            int read=input.Read(bytes,i,bytes.Length-i);
                            if(read==0) throw new EndOfStreamException();
                            i+=read;
                        }
                        if(input.ReadByte()!=-1) throw new InvalidDataException();
                    }
                    data.Add(name,bytes);
                }
            }
            return data;
        }

        // Keep backups beside each destination so the rename stays on the same volume.
        internal void Install(string root,Dictionary<string,byte[]> data,Action<string> restart)
        {
            string token=Guid.NewGuid().ToString("N");
            string suffix=".old-"+token;
            var replaced=new Stack<string>();
            try
            {
                foreach(string name in Files)
                {
                    string path=Path.Combine(root,name);
                    string next=path+".new-"+token;
                    using(var output=new FileStream(next,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        output.Write(data[name],0,data[name].Length);
                    try
                    {
                        if(name==App && AssemblyName.GetAssemblyName(next).Version.ToString(3)!=Version.ToString())
                            throw new InvalidDataException("Application version does not match the release.");
                        if(File.Exists(path)) File.Move(path,path+suffix);
                        replaced.Push(path);
                        File.Move(next,path);
                    }
                    finally { if(File.Exists(next)) File.Delete(next); }
                }
                restart(token);
            }
            catch
            {
                var errors=new List<Exception>();
                foreach(string path in replaced)
                {
                    try
                    {
                        if(File.Exists(path)) File.Delete(path);
                        if(File.Exists(path+suffix)) File.Move(path+suffix,path);
                    }
                    catch(IOException e) {errors.Add(e);}
                    catch(UnauthorizedAccessException e) {errors.Add(e);}
                }
                if(errors.Count>0) throw new AggregateException("Recovery incomplete. Keep backups ending in "+suffix,errors);
                throw;
            }
        }

        internal static void CleanBackups(string root,string token)
        {
            Guid id;
            if(!Guid.TryParseExact(token,"N",out id)) return;
            foreach(string name in Files)
            {
                try { File.Delete(Path.Combine(root,name)+".old-"+id.ToString("N")); }
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
            }
        }
    }
}
