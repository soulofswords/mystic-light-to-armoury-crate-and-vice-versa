using System;
using System.Reflection;
using System.Runtime.Serialization;
using MSI_ASUS_RGB_Bridge;
public class Regression {
    private class SteadyBoard : MsiMysticLight {
        public override int Read() { return 0x17ff1d; }
    }
    public class Lamp { public uint Color {get;set;} }
    public class Device {
        public uint Type = 0x20000;
        public string Name = "Vga 1";
        public Lamp[] Lights = { new Lamp() };
        public int Calls;
        public void Apply(){ Calls++; }
    }
    public class Sdk {
        public Device[] Devices = {};
        public int Scans;
        public Device[] Enumerate(uint type){Scans++;return Devices;}
        public void SwitchMode(){}
        public void ReleaseControl(uint type){}
    }
    static int failures;
    static void Check(bool ok,string name){
        Console.WriteLine((ok?"PASS ":"FAIL ")+name);
        if(!ok) failures++;
    }
    static int Main(){
        var sdk = new Sdk();
        var type = typeof(AsusAuraCOMController);
        var controller = (AsusAuraCOMController)FormatterServices.GetUninitializedObject(type);
        type.GetField("_sdk",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(controller,sdk);
        Check(!controller.Set(0x112233),"missing GPU fails");
        var ram = new Device{ Type=0x70000 };
        var gpu = new Device();
        sdk.Devices = new[]{ram,gpu};
        Check(controller.Set(0x112233) && gpu.Calls==1 && gpu.Lights[0].Color==0x332211,"GPU channel order");
        Check(ram.Calls==0,"RAM untouched");
        gpu.Lights[0].Color=0x563412;
        Check(controller.Read()==0x123456,"GPU read order");
        gpu.Lights=new Lamp[0];
        Check(!controller.Set(0),"empty zones fail");
        var parse = typeof(MsiMysticLight).GetMethod("ParseBoard",BindingFlags.NonPublic|BindingFlags.Static);
        Func<string,int> board = data => parse == null ? -2 : (int)parse.Invoke(null,new object[]{data});
        Check(board("M01,MS-7C91_1,JRGB1,T,1,0,0,255,F,3,5|M01,MS-7C91_1,PCH,T,1,23,255,29,F,3,5")==0x17ff1d,"PCH source");
        Check(board("M01,MS-7C91_1,PCH,F,1,23,255,29,F,3,5")==0,"disabled board");
        Check(board("M01,MS-7C91_1,PCH,T,1,256,0,0,F,3,5")==-1,"invalid channel");
        var sync = (SyncCoordinator)FormatterServices.GetUninitializedObject(typeof(SyncCoordinator));
        var flags = BindingFlags.Instance|BindingFlags.NonPublic;
        typeof(SyncCoordinator).GetField("_gate",flags).SetValue(sync,new object());
        typeof(SyncCoordinator).GetField("_asus",flags).SetValue(sync,controller);
        typeof(SyncCoordinator).GetField("_msi",flags).SetValue(sync,new SteadyBoard());
        sync.SetDirection(SyncDirection.MsiToAsus);
        var tick = typeof(SyncCoordinator).GetMethod("Tick",flags);
        tick.Invoke(sync,null);
        gpu.Lights=new[]{new Lamp()};
        int before=gpu.Calls;
        tick.Invoke(sync,null);
        tick.Invoke(sync,null);
        Check(gpu.Calls==before+1,"retry unchanged source once after failure");
        var all = type.GetMethod("SetAll");
        Func<int,bool> send = rgb => all!=null && (bool)all.Invoke(controller,new object[]{rgb});
        Check(send(0x12ab34) && gpu.Lights[0].Color==0x34ab12 && ram.Lights[0].Color==0x34ab12,"all Aura devices");
        sdk.Devices=new[]{new Device{Lights=null},ram};
        controller.ResetAnimation();
        Check(!send(0x445566) && ram.Lights[0].Color==0x665544,"isolate broken device and report partial write");
        var cross=type.Assembly.GetType("MSI_ASUS_RGB_Bridge.CrossBrand");
        var matches=cross?.GetMethod("IsGpu");
        Check(matches!=null && (bool)matches.Invoke(null,new object[]{"GPU1"}) && (bool)matches.Invoke(null,new object[]{"VGA"}) && !(bool)matches.Invoke(null,new object[]{"MB"}),"target only graphics cards");
        var read=cross?.GetMethod("StaticColor");
        string script="<root><effectList><effect key='StaticSingleEff0'><initColor><hue>0.5</hue><saturation>1</saturation><lightness>0.5</lightness></initColor></effect></effectList></root>";
        Check(read!=null && (int)read.Invoke(null,new object[]{script})==0x00ffff,"static Aura cyan");
        Check(read!=null && (int)read.Invoke(null,new object[]{script.Replace("Static","Star")})==-1,"ignore animated Aura source");
        var rainbow=type.GetMethod("Rainbow");
        gpu.Lights=new[]{new Lamp(),new Lamp(),new Lamp(),new Lamp()};
        sdk.Devices=new[]{gpu,ram};
        int prev=ram.Calls;
        Func<double,bool> frame=t=>rainbow!=null && (bool)rainbow.Invoke(controller,new object[]{false,t,3,5});
        Check(frame(0) && gpu.Lights[0].Color==255 && gpu.Lights[1].Color!=255,"rainbow spreads colors over zones");
        Check(frame(1) && gpu.Lights[0].Color!=255 && ram.Calls==prev,"rainbow moves on GPU only");
        var style=typeof(MsiMysticLight).GetMethod("RainbowSettings");
        Func<string,int> setting=data=>style==null ? -1 : (int)style.Invoke(null,new object[]{data});
        Check(setting("M01,MS-7C91_1,PCH,T,1,23,255,29,F,3,5")==35,"actual Rainbow settings override stored green");
        Check(setting("M01,MS-7C91_1,PCH,F,1,23,255,29,F,3,5")==0 && setting("M01,MS-7C91_1,PCH,T,8,23,255,29,F,3,5")==0,"disabled or steady exits rainbow");
        Check(frame(3) && gpu.Lights[0].Color==255,"full cycle repeats at top speed");
        Check((bool)rainbow.Invoke(controller,new object[]{true,0.0,1,2}) && ram.Lights[0].Color==102,"brightness scales all Aura targets");
        Check(CrossBrand.IsGpu("MSI_VGA_1") && CrossBrand.IsGpu("MSI_GPU") && !CrossBrand.IsGpu("MSI_MB"),"MSI device identifiers");
        var parseAura=cross.GetMethod("SourceStyle");
        Func<string,string> source=key=>parseAura==null ? null : (string)parseAura.Invoke(null,new object[]{script.Replace("StaticSingleEff0",key)});
        Check(source("StaticSingleEff0")=="NoAnimation","MSI constant light style");
        Check(source("BreathSingleEff0")=="Breathing","Aura breathing");
        Check(source("RainbowSingleEff0")=="Rainbow","Aura rainbow");
        Check(source("ColorCycleSingleEff0")=="ColorShift","Aura cycle");
        Check(source("StrobingSingleEff0")=="Flashing","Aura strobe");
        var anim=typeof(MsiMysticLight).GetMethod("AnimationStyle");
        Func<int,string> effect=id=>anim==null ? null : (string)anim.Invoke(null,new object[]{"M01,MS-7C91_1,PCH,T,"+id+",23,255,29,F,3,5"});
        Check(effect(4)=="Breathing" && effect(5)=="Flashing" && effect(7)=="Steady","MSI style selection");
        Check(MysticDevices.SelectStyle("NoAnimation",new[]{"Rainbow","NoAnimation"})=="NoAnimation","use native steady name");
        Check(MysticDevices.SelectStyle("ColorShift",new[]{"Rainbow"})=="Rainbow","color cycle fallback");
        Check(MysticDevices.SelectStyle("Breathing",new[]{"Off"})==null,"avoid unrelated effects");
        var draw=type.GetMethod("RenderEffect");
        Func<double,bool> breathe=t=>draw!=null && (bool)draw.Invoke(controller,new object[]{false,t,3,5,"Breathing",0x3366ff});
        Check(breathe(0) && gpu.Lights[0].Color==0xff6633 && breathe(1.5) && gpu.Lights[0].Color==0,"breathing fades the selected color");
        int calls=0;
        Check(MysticDevices.WriteWithRetry(()=>++calls==1 ? -101 : 0)==0 && calls==2,"retry a transient MSI rejection");
        calls=0;
        Check(MysticDevices.WriteWithRetry(()=>{calls++;return -2;})==-2 && calls==1,"do not repeat a full SDK timeout");
        Check(AsusAuraCOMController.Pixel("Meteor",0,0,4,0xffffff,5)!=AsusAuraCOMController.Pixel("Meteor",0,1,4,0xffffff,5),"meteor tail");
        Check(AsusAuraCOMController.Pixel("Flashing",0.75,0,1,0xffffff,5)==0,"flash dark phase");
        var moving=new SteadyBoard { Style="Rainbow" };
        var player=new EffectPlayer();
        int color;
        player.Tick(moving,controller,false,out color);
        moving.Style="Breathing";
        System.Threading.Thread.Sleep(65);
        player.Tick(moving,controller,false,out color);
        Check(player.Style=="Breathing","animated source changes noticed within 65 ms");
        int scans=sdk.Scans;
        Check(controller.Set(0) && frame(0) && sdk.Scans==scans,"reuse GPU discovery across steady and animation");
        var wave=cross.GetMethod("ReadFrequency");
        var breath=script.Replace("Static","Breath").Replace("<initColor>","<waveList><wave><freq>0.75</freq></wave></waveList><initColor>");
        Check(wave!=null && (double)wave.Invoke(null,new object[]{breath})==0.75,"read Aura breathing frequency");
        var batch=typeof(MysticDevices).GetMethod("CanStream");
        Check(batch!=null && (bool)batch.Invoke(null,new object[]{"MSI_MB","Breathing",true}) &&
            !(bool)batch.Invoke(null,new object[]{"MSI_GPU","Breathing",true}) &&
            !(bool)batch.Invoke(null,new object[]{"MSI_MB","Breathing",false}),"batch only on capable motherboards");
        Check(Tray.ModeIndex(null)==0 && Tray.ModeIndex("bad")==0 && Tray.ModeIndex("all")==4,"tray defaults to GPU and validates saved mode");
        string testKey=@"Software\MysticAuraTest_"+Guid.NewGuid().ToString("N");
        using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(testKey))
        {
            string command="\"C:\\My Folder\\RGB Bridge.exe\" --signin";
            Tray.SetStartup(key,"test",command,true);
            Check(command.Equals(key.GetValue("test")),"startup command preserves quoted path");
            key.SetValue("other","keep");
            Tray.SetStartup(key,"test",command,false);
            Check(key.GetValue("test")==null && "keep".Equals(key.GetValue("other")),"disable only bridge startup");
        }
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(testKey);
        var current=new Version(1,4,0);
        string release="{\"tag_name\":\"v1.10.0\",\"assets\":[{\"name\":\"Mystic-Light-Armoury-Crate-v1.10.0.zip\",\"size\":3,\"digest\":\"sha256:"+new string('a',64)+"\"}]}";
        var newer=Updates.Parse(release,current);
        Check(newer.Version==new Version(1,10,0),"compare numeric GitHub versions");
        Check(Updates.Parse(release,newer.Version)==null && Updates.Parse(release,new Version(2,0,0))==null,"skip current and older releases");
        foreach(var bad in new[]{release.Insert(1,"\"prerelease\":true,"),release.Insert(1,"\"draft\":true,"),
            release.Replace("sha256:",""),release.Replace(".zip",".exe"),release.Replace("v1.10.0","v1.10.0-beta")})
        {
            bool refused=false;
            try { Updates.Parse(bad,current); } catch(System.IO.InvalidDataException) {refused=true;}
            Check(refused,"reject unsuitable release metadata");
        }
        bool corrupt=false;
        try { newer.Verify(new byte[3]); } catch(System.IO.InvalidDataException) {corrupt=true;}
        Check(corrupt,"reject corrupt ZIP before install");
        var dir=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid().ToString("N")));
        string dll=System.IO.Path.Combine(dir.FullName,MsiSdk.Library);
        try
        {
            foreach(string entry in new[]{"MysticLight_SDK_x64.dll",MsiSdk.Entry})
            {
                using(var zip=new System.IO.MemoryStream())
                {
                    using(var archive=new System.IO.Compression.ZipArchive(zip,System.IO.Compression.ZipArchiveMode.Create,true))
                    using(var output=archive.CreateEntry(entry).Open()) output.Write(new byte[321848],0,321848);
                    bool rejected=false;
                    try {MsiSdk.Ensure(dir.FullName,()=>zip.ToArray());}
                    catch(System.IO.InvalidDataException){rejected=true;}
                    Check(rejected && dir.GetFiles().Length==0,"reject wrong or corrupt SDK "+entry);
                }
            }
            System.IO.File.WriteAllText(dll,"existing");
            bool blocked=false;
            try {MsiSdk.Ensure(dir.FullName,()=>{throw new Exception("unexpected download");});}
            catch(System.IO.InvalidDataException){blocked=true;}
            Check(blocked && System.IO.File.ReadAllText(dll)=="existing","preserve unrecognized SDK");
        }
        finally { System.IO.File.Delete(dll);dir.Delete(); }
        Check(AuraSetup.Choose(true,true,false)==AuraSetup.Setup.Ready,"use existing Aura without network");
        Check(AuraSetup.Choose(true,false,true)==AuraSetup.Setup.RepairSdk,"restore missing Aura SDK from cache");
        Check(AuraSetup.Choose(true,false,false)==AuraSetup.Setup.AsusInstaller,"fetch ASUS installer without cache");
        Check(AuraSetup.Choose(false,true,true)==AuraSetup.Setup.AsusInstaller,"SDK alone needs Lighting Service");
        Check(AuraSetup.Choose(false,false,false)==AuraSetup.Setup.AsusInstaller,"fresh Aura setup");
        AuraSetup.Ensure(AuraSetup.Setup.AsusInstaller,()=>true);
        bool refusedAura=false;
        try { AuraSetup.Extract(new byte[16],System.IO.Path.GetTempPath()); }
        catch(System.IO.InvalidDataException){refusedAura=true;}
        Check(refusedAura,"reject invalid ASUS archive");
        return failures;
    }
}
