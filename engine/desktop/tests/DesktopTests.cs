// Built as an asInvoker console harness; never starts the packet engine or ChatGPT.
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Windows.Forms;
using System.Xml;

namespace SmartDNS {
    static class DesktopTests {
        static int checks;
        static void Assert(bool value,string message) {if(!value)throw new Exception(message);checks++;Console.WriteLine("PASS "+message);}
        static T Field<T>(object instance,string name) {return (T)instance.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(instance);}
        static object Call(object instance,string name,params object[] args) {return instance.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(instance,args);}
        static void StartupContract() {
            string executable=@"C:\Bridge & тест\AppBridge.exe";
            var doc=new XmlDocument();doc.LoadXml(StartupManager.Definition(executable,"S-1-5-21-1234"));
            var ns=new XmlNamespaceManager(doc.NameTable);ns.AddNamespace("t","http://schemas.microsoft.com/windows/2004/02/mit/task");
            Assert(doc.SelectSingleNode("//t:LogonTrigger/t:UserId",ns).InnerText=="S-1-5-21-1234","Startup is scoped to the current user");
            Assert(doc.SelectSingleNode("//t:Principal/t:LogonType",ns).InnerText=="InteractiveToken","Startup uses an interactive desktop without stored credentials");
            Assert(doc.SelectSingleNode("//t:Principal/t:RunLevel",ns).InnerText=="HighestAvailable","Startup requests the elevation required by WinDivert");
            Assert(doc.SelectSingleNode("//t:Exec/t:Command",ns).InnerText==executable,"Startup preserves spaces, XML characters and Unicode paths");
            Assert(doc.SelectSingleNode("//t:Exec/t:Arguments",ns).InnerText=="--autostart","Startup opens in the tray");
            Assert(doc.SelectSingleNode("//t:Settings/t:ExecutionTimeLimit",ns).InnerText=="PT0S","Windows will not terminate Bridge after a task time limit");
            Assert(StartupManager.Matches(doc.OuterXml,executable)&&!StartupManager.Matches(doc.OuterXml,@"C:\Other\AppBridge.exe"),"A portable copy only owns its own startup action");
            string task="SmartDNS-App-Bridge-TEST-"+Guid.NewGuid().ToString("N");
            string own=Application.ExecutablePath;
            try {
                StartupManager.SetEnabled(own,true,task);
                Assert(StartupManager.IsEnabled(own,task),"Windows registered and enabled the logon task");
                StartupManager.SetEnabled(Path.Combine(Path.GetTempPath(),"OtherBridge.exe"),false,task);
                Assert(StartupManager.IsEnabled(own,task),"Disabling a different portable copy preserves the registered task");
                StartupManager.SetEnabled(own,false,task);
                Assert(!StartupManager.IsEnabled(own,task),"Disabling startup removes the Windows task");
                StartupManager.SetEnabled(own,false,task);
                Assert(!StartupManager.IsEnabled(own,task),"Disabling an absent startup task is safe");
            } finally {StartupManager.SetEnabled(own,false,task);}
        }
        static void LaunchContract() {
            var gate=new LaunchGate();gate.Arm(true);
            Assert(!gate.Take(false,true)&&!gate.Take(true,false),"ChatGPT waits for a ready backend owned by this application");
            Assert(gate.Take(true,true)&&!gate.Take(true,true),"ChatGPT launches at most once per connection");
            gate.Arm(true);gate.Cancel();Assert(!gate.Take(true,true),"Disconnect cancels pending ChatGPT launch");
            gate.Arm(false);Assert(!gate.Take(true,true),"Unchecked ChatGPT setting prevents launch");
        }
        static void CheckboxContract() {
            using(var host=new Form())using(var check=new SoftCheckBox {Text="Запускать ChatGPT при подключении",Size=new Size(415,28),Checked=true}) {
                host.Controls.Add(check);host.Show();check.Focus();Application.DoEvents();
                Assert(check.AccessibilityObject.Role==AccessibleRole.CheckButton&&(check.AccessibilityObject.State&AccessibleStates.Checked)!=0,"Checkbox exposes its role and checked state to accessibility tools");
                var down=typeof(CheckBox).GetMethod("OnKeyDown",BindingFlags.NonPublic|BindingFlags.Instance);
                var up=typeof(CheckBox).GetMethod("OnKeyUp",BindingFlags.NonPublic|BindingFlags.Instance);
                down.Invoke(check,new object[]{new KeyEventArgs(Keys.Space)});up.Invoke(check,new object[]{new KeyEventArgs(Keys.Space)});
                Assert(!check.Checked,"Space toggles the focused checkbox");
                check.Checked=true;check.Enabled=false;
                using(var bitmap=new Bitmap(check.Width,check.Height)) {
                    check.DrawToBitmap(bitmap,check.ClientRectangle);int readable=0;
                    for(int y=0;y<bitmap.Height;y++)for(int x=40;x<bitmap.Width;x++) {var c=bitmap.GetPixel(x,y);if(c.R>120&&c.G>120&&c.B>120)readable++;}
                    Assert(readable>150,"Disabled checkbox caption remains readable on the dark background");
                }
                host.Close();
            }
        }
        static void Layout(string output,float factor) {
            using(var form=new AppForm(true,output,false,false)) {
                // Avoid preview's timer/screen capture: use DrawToBitmap without a display dependency.
                form.Show();Field<System.Windows.Forms.Timer>(form,"timer").Stop();
                if(factor!=1f){form.Scale(new SizeF(factor,factor));Call(form,"ScaleFonts",form,factor);}
                Call(form,"FitToScreen");form.CreateControl();Call(form,"ShowPage","settings");
                foreach(Control c in form.Controls)Assert(c.Right<=form.ClientSize.Width+1&&c.Bottom<=form.ClientSize.Height+1,"Top-level content fits the actual window: "+c.GetType().Name+" ("+factor+")");
                var server=Field<TextBox>(form,"server");server.Text="203.0.113.42";
                Field<SoftCheckBox>(form,"launchChatGPT").Checked=true;
                Field<SoftCheckBox>(form,"quic").Checked=true;
                foreach(bool running in new[]{false,true}) {
                    typeof(AppForm).GetField("state",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(form,running?"running":"stopped");
                    Call(form,"UpdateSettingsState",running);
                    Assert(server.Enabled&&server.ReadOnly==running,"Server field stays readable and only locks editing while connected ("+factor+")");
                    Assert(Field<SoftCheckBox>(form,"startWithWindows").Enabled,"Startup remains available while connected ("+factor+")");
                    Assert(Field<SoftCheckBox>(form,"launchChatGPT").Enabled!=running,"ChatGPT preference follows connection settings lock ("+factor+")");
                    var left=Field<SoftCheckBox>(form,"startWithWindows");var right=Field<SoftCheckBox>(form,"launchChatGPT");
                    Assert(!left.Bounds.IntersectsWith(right.Bounds)&&right.Right<=right.Parent.Width,"Checkbox columns fit without overlap ("+factor+")");
                    using(var bitmap=new Bitmap(form.Width,form.Height)) {
                        form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,form.Size));
                        bitmap.Save(Path.Combine(output,"settings-"+(int)(factor*100)+(running?"-connected":"-idle")+".png"));
                    }
                }
            }
        }
        [STAThread] public static int Main(string[] args) {
            try {
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                string output=args[0];Directory.CreateDirectory(output);
                StartupContract();LaunchContract();CheckboxContract();
                foreach(float factor in new[]{1f,1.25f,1.5f})Layout(output,factor);
                Console.WriteLine("Desktop checks passed: "+checks);return 0;
            } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        }
    }
}
