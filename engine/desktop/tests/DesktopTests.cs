// Built as an asInvoker console harness; never starts the packet engine or ChatGPT.
using System;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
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
                Assert(!typeof(CheckBox).IsAssignableFrom(typeof(SoftCheckBox)),"Checkbox has no inherited native renderer");
                var className=new StringBuilder(256);GetClassName(check.Handle,className,className.Capacity);
                Assert(className.ToString().IndexOf("BUTTON",StringComparison.OrdinalIgnoreCase)<0,"Checkbox HWND is not a native BUTTON");
                int changes=0;check.CheckedChanged+=delegate{changes++;};
                SendMessage(check.Handle,0x201,new IntPtr(1),new IntPtr((10<<16)|50));
                SendMessage(check.Handle,0x202,IntPtr.Zero,new IntPtr((10<<16)|50));
                Assert(!check.Checked&&changes==1,"Mouse click on the caption toggles the checkbox once");
                check.AccessibilityObject.DoDefaultAction();
                Assert(check.Checked&&changes==2,"Accessibility action toggles the checkbox once");
                Assert(check.AccessibilityObject.Role==AccessibleRole.CheckButton&&(check.AccessibilityObject.State&AccessibleStates.Checked)!=0,"Checkbox exposes its role and checked state to accessibility tools");
                var down=typeof(SoftCheckBox).GetMethod("OnKeyDown",BindingFlags.NonPublic|BindingFlags.Instance);
                var up=typeof(SoftCheckBox).GetMethod("OnKeyUp",BindingFlags.NonPublic|BindingFlags.Instance);
                down.Invoke(check,new object[]{new KeyEventArgs(Keys.Space)});up.Invoke(check,new object[]{new KeyEventArgs(Keys.Space)});
                Assert(!check.Checked,"Space toggles the focused checkbox");
                check.Checked=true;check.Enabled=false;
                check.PerformClick();check.AccessibilityObject.DoDefaultAction();
                Assert(check.Checked,"Disabled checkbox rejects click and accessibility activation");
                check.Enabled=true;down.Invoke(check,new object[]{new KeyEventArgs(Keys.Space)});check.Enabled=false;
                up.Invoke(check,new object[]{new KeyEventArgs(Keys.Space)});
                Assert(check.Checked,"Disabling during Space cancels the pending toggle");
                using(var bitmap=new Bitmap(check.Width,check.Height)) {
                    check.DrawToBitmap(bitmap,check.ClientRectangle);int readable=0;
                    for(int y=0;y<bitmap.Height;y++)for(int x=40;x<bitmap.Width;x++) {var c=bitmap.GetPixel(x,y);if(c.R>120&&c.G>120&&c.B>120)readable++;}
                    Assert(readable>150,"Disabled checkbox caption remains readable on the dark background");
                }
                host.Close();
            }
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder name,int count);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wparam,IntPtr lparam);
        static void Pump(int milliseconds) {
            var watch=Stopwatch.StartNew();while(watch.ElapsedMilliseconds<milliseconds){Application.DoEvents();Thread.Sleep(10);}
        }
        static void ScreenMatches(SoftCheckBox check,string phase) {
            using(var expected=new Bitmap(check.Width,check.Height))using(var actual=new Bitmap(check.Width,check.Height)) {
                using(var cg=check.CreateGraphics())expected.SetResolution(cg.DpiX,cg.DpiY);
                // Capture first: WM_PRINT must never prepare the screen for this assertion.
                using(var g=Graphics.FromImage(actual))g.CopyFromScreen(check.PointToScreen(Point.Empty),Point.Empty,check.Size);
                check.DrawToBitmap(expected,check.ClientRectangle);
                int different=0,light=0;
                for(int y=0;y<actual.Height;y++)for(int x=0;x<actual.Width;x++) {
                    var a=actual.GetPixel(x,y);var b=expected.GetPixel(x,y);
                    if(Math.Abs(a.R-b.R)>12||Math.Abs(a.G-b.G)>12||Math.Abs(a.B-b.B)>12)different++;
                    if(x>40&&a.R>120&&a.G>120&&a.B>120)light++;
                }
                Assert(light>120,"Live checkbox caption is visible: "+phase+" / "+check.Text);
                Assert(different<actual.Width*actual.Height*.025,"Live pixels match the sole renderer: "+phase+" / "+check.Text+" (different="+different+")");
            }
        }
        static void CaptureLive(AppForm form,string output,string phase) {
            foreach(string name in new[]{"quic","startWithWindows","launchChatGPT"})ScreenMatches(Field<SoftCheckBox>(form,name),phase);
            using(var bitmap=new Bitmap(form.Width,form.Height)) {
                using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(form.Location,Point.Empty,form.Size);
                bitmap.Save(Path.Combine(output,"live-"+phase+".png"));
            }
        }
        static void LiveWindow(string output) {
            Assert(Path.GetFileName(typeof(AppForm).Assembly.Location)=="AppBridge.exe","Live window uses the actual release assembly");
            var cursor=Cursor.Position;
            using(var form=new AppForm(false,null)) {
                try {
                    Cursor.Position=new Point(0,0);form.TopMost=true;form.Show();form.Activate();
                    // Normal startup, real polling timer, no preview and no packet engine.
                    Pump(1300);CaptureLive(form,output,"startup");
                    for(int i=0;i<3;i++) {
                        Field<SoftButton>(form,"navHome").PerformClick();Pump(60);
                        Field<SoftButton>(form,"navLogs").PerformClick();Pump(60);
                        Field<SoftButton>(form,"navSettings").PerformClick();Pump(100);
                    }
                    CaptureLive(form,output,"tabs-and-timer");
                    form.Hide();Pump(80);form.Show();form.Activate();Pump(300);
                    CaptureLive(form,output,"restore");
                    Field<System.Windows.Forms.Timer>(form,"timer").Stop();
                    Field<SoftCheckBox>(form,"launchChatGPT").Checked=true;
                    Call(form,"UpdateSettingsState",true);form.Refresh();Pump(100);
                    CaptureLive(form,output,"locked");
                    foreach(string name in new[]{"quic","startWithWindows","launchChatGPT"}) {
                        var c=Field<SoftCheckBox>(form,name);c.Invalidate(new Rectangle(0,c.Height/2,c.Width,c.Height/2));c.Update();
                    }
                    Pump(100);CaptureLive(form,output,"partial-repaint");
                } finally {
                    typeof(AppForm).GetField("exiting",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(form,true);
                    form.Close();Cursor.Position=cursor;
                }
            }
        }
        static void AllPages(string output) {
            using(var form=new AppForm(true,output,false,false)) {
                form.TopMost=true;form.Show();Pump(100);Field<System.Windows.Forms.Timer>(form,"timer").Stop();
                var overview=Field<Overview>(form,"overview");overview.Gateway="203.0.113.42";overview.Apps["ChatGPT.exe"]=0;overview.Apps["codex.exe"]=0;
                foreach(string mode in new[]{"normal","compact","maximized"}) {
                    if(mode=="compact")form.Size=new Size(650,540);
                    if(mode=="maximized")form.WindowState=FormWindowState.Maximized;
                    foreach(string page in new[]{"home","settings","logs"}) {
                        Call(form,"ShowPage",page);Pump(150);
                        var vp=Field<Panel>(form,"viewport");
                        Assert(!vp.HorizontalScroll.Visible,page+" fits window width in "+mode);
                        Label title=Field<Label>(form,page=="home"?"homeTitle":page=="settings"?"settingsTitle":"journalTitle");
                        Assert(title.Height>=title.GetPreferredSize(new Size(title.Width,0)).Height,"Full title including descenders: "+mode+" / "+page);
                        Assert(title.Font.SizeInPoints==19,"Consistent heading size: "+page);
                        if(page=="logs") {
                            var box=Field<RichTextBox>(form,"logBox");
                            Assert(box.Font.SizeInPoints>=11&&!box.Visible&&Field<Label>(form,"emptyTitle").Visible,"Legible empty journal without scrollbars");
                            var buttons=new[]{"diagnostic","logsFilter","copyLogs","folderButton"}.Select(n=>Field<SoftButton>(form,n)).ToArray();
                            Assert(buttons.All(b=>b.Width>=TextRenderer.MeasureText(b.Text,b.Font).Width),"Toolbar captions fit "+mode);
                        }
                        if(page=="home") {
                            var values=Field<Label[]>(form,"metricValues");
                            Assert(values.Select(v=>v.Top).Distinct().Count()==1,"Counter values share a baseline: "+mode);
                            var k=Field<SoftButton>(form,"connect");var t=Field<Label>(form,"stateTitle");
                            Assert(!k.Bounds.IntersectsWith(t.Bounds),"Connection action clears status text "+mode);
                        }
                        using(var bm=new Bitmap(form.ClientSize.Width,form.ClientSize.Height)) {
                            using(var g=Graphics.FromImage(bm))g.CopyFromScreen(form.PointToScreen(Point.Empty),Point.Empty,bm.Size);
                            bm.Save(Path.Combine(output,mode+"-"+page+".png"));
                        }
                    }
                }
                form.WindowState=FormWindowState.Normal;form.Size=new Size(960,700);
                overview.State="running";overview.Active=2;overview.ViaServer=23;overview.Direct=4;overview.Apps["ChatGPT.exe"]=1;
                overview.Recent.Add(new System.Collections.Generic.Dictionary<string,object>{{"host","chatgpt.com"},{"route","GATEWAY"},{"result","ok"}});
                Call(form,"ShowPage","home");Call(form,"UpdateSettingsState",true);Field<SoftButton>(form,"connect").Text="Отключить";Pump(80);
                foreach(string phase in new[]{"running","events"}) {
                    if(phase=="events"){
                        Call(form,"ShowPage","logs");var box=Field<RichTextBox>(form,"logBox");
                        string sample="12:30:01  INFO  Мост готов\n12:30:04  INFO  GATEWAY  chatgpt.com\n12:30:05  INFO  DIRECT  example.com";
                        Call(form,"UpdateEmptyJournal",sample);box.Text=sample;
                        Assert(box.Visible&&!Field<Label>(form,"emptyTitle").Visible,"Populated journal shows readable log");Pump(80);
                    }
                    using(var bm=new Bitmap(form.ClientSize.Width,form.ClientSize.Height)){
                        using(var g=Graphics.FromImage(bm))g.CopyFromScreen(form.PointToScreen(Point.Empty),Point.Empty,bm.Size);
                        bm.Save(Path.Combine(output,phase+".png"));
                    }
                }
                form.Close();
            }
        }
        static void Layout(string output,float factor) {
            using(var form=new AppForm(true,output,false,false)) {
                // Avoid preview's timer/screen capture: use DrawToBitmap without a display dependency.
                form.Show();Pump(100);Field<System.Windows.Forms.Timer>(form,"timer").Stop();
                // Resize the real frame; increase the configured text independently of available space.
                form.Size=new Size((int)(1110/factor), (int)(800/factor));
                form.CreateControl();Call(form,"ShowPage","settings");
                var panel=Field<TableLayoutPanel>(form,"options");
                foreach(Control c in panel.Controls)if(c is Label||c is SoftCheckBox||c is SoftButton)c.Font=new Font(c.Font.FontFamily,c.Font.Size*factor,c.Font.Style);
                foreach(string field in new[]{"server","processes","domains"}) {
                    var input=Field<TextBox>(form,field);input.Font=new Font(input.Font.FontFamily,input.Font.Size*factor,input.Font.Style);
                }
                panel.PerformLayout();Application.DoEvents();
                Assert(Math.Abs(form.Width-(int)(1110/factor))<=1||factor==1f,"Resizing changes the real window width");
                var viewport=Field<Panel>(form,"viewport");
                if(factor>1) {
                    var button=Field<SoftButton>(form,"save");
                    viewport.ScrollControlIntoView(button);Pump(50);
                    var visible=viewport.RectangleToScreen(viewport.ClientRectangle);
                    var actual=button.RectangleToScreen(button.ClientRectangle);
                    Assert(visible.Contains(actual),"Save remains reachable by scrolling a short window: viewport="+visible+" save="+actual+
                        " page="+panel.Parent.Bounds+" table="+panel.Bounds+" scroll="+viewport.AutoScrollPosition+" min="+viewport.AutoScrollMinSize);
                    viewport.AutoScrollPosition=Point.Empty;
                }
                Assert(form.FormBorderStyle==FormBorderStyle.Sizable&&form.MaximizeBox&&form.Text=="SmartDNS App Bridge","Full native caption and resizable window");
                foreach(var c in panel.Controls.OfType<SoftCheckBox>()) {
                    int h=c.GetPreferredSize(new Size(c.Width,0)).Height;
                    Assert(c.Height>=h-1,"Complete checkbox caption at increased text size: "+c.Text);
                }
                Assert(panel.GetColumnWidths()[0]>0 && Math.Abs(panel.GetColumnWidths()[0]-panel.GetColumnWidths()[2])<=2,"Balanced settings columns after resizing");
                Assert(panel.Controls.OfType<Label>().All(c=>c.Height>=c.GetPreferredSize(new Size(c.Width,0)).Height-1),"Labels have enough height for wrapped text");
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
                StartupContract();LaunchContract();CheckboxContract();LiveWindow(output);AllPages(output);
                foreach(float factor in new[]{1f,1.25f,1.5f})Layout(output,factor);
                Console.WriteLine("Desktop checks passed: "+checks);return 0;
            } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        }
    }
}
