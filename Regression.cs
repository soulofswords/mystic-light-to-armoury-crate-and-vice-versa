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
        public Device[] Enumerate(uint type){return Devices;}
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
        return failures;
    }
}
