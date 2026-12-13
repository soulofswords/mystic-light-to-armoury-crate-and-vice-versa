using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace MSI_ASUS_RGB_Bridge
{
    internal static class MsiSdk
    {
        internal const string Library="MysticLight_SDK.dll";
        const string Url="https://download.msi.com/uti_exe/Mystic_light_SDK.zip";
        internal const string Entry="Mystic_light_SDK_1.0.0.08/"+Library;
        const string Hash="E95D541746ED036B1D5BA3E37F401E69ABA498E2E1303002AD250CF19C51158F";

        static bool Matches(Stream stream)
        {
            using(var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")==Hash;
        }

        internal static bool Valid(string folder)
        {
            string path=Path.Combine(folder,Library);
            if(!File.Exists(path)) return false;
            using(var file=File.OpenRead(path)) return Matches(file);
        }

        static byte[] Fetch()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using(var handler=new HttpClientHandler { AllowAutoRedirect=false })
            using(var client=new HttpClient(handler) { Timeout=TimeSpan.FromSeconds(45),
                MaxResponseContentBufferSize=8*1024*1024 })
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("MysticAuraBridge/1.5");
                var uri=new Uri(Url);
                for(int i=0;i<4;i++)
                {
                    using(var response=client.GetAsync(uri).GetAwaiter().GetResult())
                    {
                        if(response.IsSuccessStatusCode)
                            return response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                        if((int)response.StatusCode/100!=3 || response.Headers.Location==null)
                            response.EnsureSuccessStatusCode();
                        uri=new Uri(uri,response.Headers.Location);
                        if(uri.Scheme!="https" || !uri.IsDefaultPort ||
                            !uri.Host.EndsWith(".msi.com",StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Unexpected download host.");
                    }
                }
                throw new InvalidDataException("Too many MSI redirects.");
            }
        }

        internal static void Ensure(string folder,Func<byte[]> fetch=null)
        {
            if(Valid(folder)) return;
            string path=Path.Combine(folder,Library);
            if(File.Exists(path))
                throw new InvalidDataException("The existing MSI SDK is unverified. Move it out of "+folder+" and retry.");
            byte[] zip=fetch==null ? Fetch() : fetch();
            using(var archive=new ZipArchive(new MemoryStream(zip),ZipArchiveMode.Read))
            {
                var entry=archive.GetEntry(Entry);
                if(entry==null || entry.Length!=321848)
                    throw new InvalidDataException("MSI's SDK package changed. Check for a bridge update.");
                var dll=new byte[321848];
                using(var input=entry.Open())
                {
                    for(int pos=0;pos<dll.Length;)
                    {
                        int n=input.Read(dll,pos,dll.Length-pos);
                        if(n==0) throw new EndOfStreamException();
                        pos+=n;
                    }
                    if(input.ReadByte()!=-1 || !Matches(new MemoryStream(dll)))
                        throw new InvalidDataException("MSI SDK verification failed. Check for a bridge update.");
                }
                string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        output.Write(dll,0,dll.Length);
                    try { File.Move(temp,path); }
                    catch(IOException) { if(!Valid(folder)) throw; }
                }
                finally { if(File.Exists(temp)) File.Delete(temp); }
            }
        }
    }
}
