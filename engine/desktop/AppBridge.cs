// SmartDNS App Bridge desktop shell. .NET Framework 4.8 / C# 5.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DesktopTests")]
[assembly: AssemblyTitle("SmartDNS App Bridge")]
[assembly: AssemblyDescription("Selective application routing for SmartDNS AI Gateway")]
[assembly: AssemblyCompany("Flaunti")]
[assembly: AssemblyProduct("SmartDNS App Bridge")]
[assembly: AssemblyVersion("0.1.10.0")]
[assembly: AssemblyFileVersion("0.1.10.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8",FrameworkDisplayName=".NET Framework 4.8")]

namespace SmartDNS {
    static class Theme {
        public static readonly Color Bg = Color.FromArgb(15,17,24), Card = Color.FromArgb(24,27,38),
            Border = Color.FromArgb(41,45,61), Text = Color.FromArgb(238,240,248),
            Muted = Color.FromArgb(173,180,199), ReadOnlyText = Color.FromArgb(184,190,207), Purple = Color.FromArgb(157,128,255),
            PurpleFill = Color.FromArgb(115,82,220), Green = Color.FromArgb(100,216,168),
            Amber = Color.FromArgb(239,188,103), Red = Color.FromArgb(242,133,144);
        public static GraphicsPath Round(RectangleF r, float radius) {
            float d = radius*2; var p = new GraphicsPath();
            p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90);
            p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90); p.CloseFigure(); return p;
        }
        public static void Box(Graphics g, RectangleF r, Color color, float radius, Color? border=null) {
            using(var p=Round(r,radius)) { using(var b=new SolidBrush(color)) g.FillPath(b,p);
                if(border.HasValue) using(var pen=new Pen(border.Value)) g.DrawPath(pen,p); }
        }
        public static void TextAt(Graphics g,string text,float size,Color color,float x,float y,float width=700,float height=36,bool bold=false) {
            using(var f=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var b=new SolidBrush(color))
            using(var format=new StringFormat { Trimming=StringTrimming.EllipsisCharacter, FormatFlags=StringFormatFlags.NoWrap })
                g.DrawString(text,f,b,new RectangleF(x,y,width,height),format);
        }
        public static void Dot(Graphics g,float x,float y,Color color,float size=7) { using(var b=new SolidBrush(color)) g.FillEllipse(b,x,y,size,size); }
        public static void BridgeMark(Graphics g,float x,float y,float size) {
            using(var pen=new Pen(Purple,Math.Max(2,size/13))) {
                pen.StartCap=pen.EndCap=LineCap.Round;
                g.DrawLine(pen,x+size*.2f,y+size*.72f,x+size*.2f,y+size*.4f);
                g.DrawBezier(pen,x+size*.2f,y+size*.42f,x+size*.2f,y+size*.08f,x+size*.8f,y+size*.08f,x+size*.8f,y+size*.42f);
                g.DrawLine(pen,x+size*.8f,y+size*.4f,x+size*.8f,y+size*.72f);
                g.DrawLine(pen,x+size*.5f,y+size*.38f,x+size*.5f,y+size*.76f);
            }
            Dot(g,x+size*.12f,y+size*.7f,Purple,size*.16f); Dot(g,x+size*.42f,y+size*.7f,Purple,size*.16f); Dot(g,x+size*.72f,y+size*.7f,Purple,size*.16f);
        }
    }
    // A complete custom control: no native BUTTON window/theme participates in painting.
    class SoftButton : Control, IButtonControl {
        public bool Primary, Selected, Quiet; public string Glyph=""; bool hover,pressed,isDefault;
        public DialogResult DialogResult {get;set;}
        public SoftButton() {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|
                     ControlStyles.ResizeRedraw|ControlStyles.Selectable|ControlStyles.StandardClick,true);
            Font=new Font("Segoe UI",10); BackColor=Theme.Bg; ForeColor=Theme.Text;
            Cursor=Cursors.Hand;TabStop=true;AccessibleRole=AccessibleRole.PushButton;
        }
        public void NotifyDefault(bool value) {isDefault=value;Invalidate();}
        public void PerformClick() {if(!Enabled||!Visible)return;OnClick(EventArgs.Empty);if(DialogResult!=DialogResult.None&&FindForm()!=null)FindForm().DialogResult=DialogResult;}
        protected override void OnMouseEnter(EventArgs e) {hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e) {hover=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e) {if(Enabled&&e.Button==MouseButtons.Left){Focus();pressed=true;Invalidate();}base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e) {pressed=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnGotFocus(EventArgs e) {Invalidate();base.OnGotFocus(e);}
        protected override void OnLostFocus(EventArgs e) {pressed=false;Invalidate();base.OnLostFocus(e);}
        protected override void OnEnabledChanged(EventArgs e) {pressed=false;Invalidate();base.OnEnabledChanged(e);}
        protected override void OnTextChanged(EventArgs e) {Invalidate();base.OnTextChanged(e);}
        protected override bool IsInputKey(Keys keyData) {return keyData==Keys.Space||keyData==Keys.Enter||base.IsInputKey(keyData);}
        protected override void OnKeyDown(KeyEventArgs e) {
            if(e.KeyCode==Keys.Space){pressed=true;Invalidate();e.Handled=true;}
            else if(e.KeyCode==Keys.Enter){PerformClick();e.Handled=true;}
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e) {
            if(e.KeyCode==Keys.Space&&pressed){pressed=false;Invalidate();PerformClick();e.Handled=true;}
            base.OnKeyUp(e);
        }
        protected override void OnPaintBackground(PaintEventArgs e) {e.Graphics.Clear(BackColor);}
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Color fill=Primary?Theme.PurpleFill:(Selected?Color.FromArgb(40,34,62):(Quiet?(BackColor):Theme.Card));
            if(hover&&Enabled)fill=Primary?Color.FromArgb(133,99,239):Color.FromArgb(44,43,63);
            if(pressed&&Enabled)fill=Primary?Color.FromArgb(92,62,188):Color.FromArgb(52,48,73);
            if(!Enabled)fill=Color.FromArgb(36,37,48);
            float scale=g.DpiX/96f;
            Theme.Box(g,new RectangleF(.5f,.5f,Width-1,Height-1),fill,Math.Min(9*scale,(Height-1)/2),((Focused&&ShowFocusCues)||isDefault)?(Color?)Theme.Purple:(Quiet?null:(Color?)Theme.Border));
            Color text=!Enabled?Theme.Muted:(Selected?Theme.Purple:Theme.Text);
            if(Glyph.Length>0) {
                float cx=Width/2f,cy=Height/2f,d=Math.Min(Width,Height)*.15f;
                using(var pen=new Pen(text,Math.Max(1.2f,scale*1.35f))){pen.StartCap=pen.EndCap=LineCap.Round;
                    if(Glyph=="close"){g.DrawLine(pen,cx-d,cy-d,cx+d,cy+d);g.DrawLine(pen,cx+d,cy-d,cx-d,cy+d);}
                    else g.DrawLine(pen,cx-d,cy,cx+d,cy);
                }
            } else TextRenderer.DrawText(g,Text,Font,ClientRectangle,text,TextFormatFlags.NoPrefix|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);

        }
        protected override AccessibleObject CreateAccessibilityInstance(){return new ButtonAccessible(this);}
        class ButtonAccessible : ControlAccessibleObject {
            readonly SoftButton owner;public ButtonAccessible(SoftButton button):base(button){owner=button;}
            public override AccessibleRole Role {get{return AccessibleRole.PushButton;}}
            public override string DefaultAction {get{return "Нажать";}}
            public override string Name {get{return owner.AccessibleName??owner.Text;}set{owner.AccessibleName=value;}}
            public override void DoDefaultAction(){owner.PerformClick();}
        }
    }
    class Overview {
        public string AppNotice="";
        public string State="stopped", Message="", Gateway="", ServerStatus="Сервер не проверен";
        public bool Zapret; public int Active, ViaServer, Direct, Errors, Resets;
        public List<Dictionary<string,object>> Recent=new List<Dictionary<string,object>>();
        public Dictionary<string,int> Apps=new Dictionary<string,int>();
    }
    static class Value {
        public static string Str(Dictionary<string,object> d,string k) { object x; return d!=null&&d.TryGetValue(k,out x)&&x!=null?Convert.ToString(x,CultureInfo.InvariantCulture):""; }
        public static double Num(Dictionary<string,object> d,string k) { double n; return Double.TryParse(Str(d,k),NumberStyles.Any,CultureInfo.InvariantCulture,out n)?n:0; }
        public static DateTime LocalTime(double epoch) { return new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(epoch).ToLocalTime(); }
        public static IEnumerable<object> Array(object o) { return o is IEnumerable&&!(o is string)?((IEnumerable)o).Cast<object>():Enumerable.Empty<object>(); }
    }
    class CommandResult { public int Code; public string Output; }
    partial class AppForm : Form {
        const string StopEvent=@"Global\SmartDNS.AppBridge.v0.1.Stop", BackendMutex=@"Global\SmartDNS.AppBridge.v0.1.Mutex";
        readonly string root=AppDomain.CurrentDomain.BaseDirectory;
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        readonly bool preview; readonly string previewDir;
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        NotifyIcon tray; Icon iconOn,iconOff;
        SoftButton connect,diagnostic,navHome,navSettings,navLogs,save,logsFilter,copyLogs;
        Overview overview; Panel home,settings,logsPage; Label footer,statusNotice,settingsNotice,diagnosticOutput;
        TextBox server,processes,domains; RichTextBox logBox; SoftCheckBox quic,launchChatGPT,startWithWindows; Process child;
        bool loadingStartup,startupBusy; string startupError="",startupFeedback="";
        Dictionary<string,object> config,status; bool busy,exiting,showErrorsOnly,probeOK,saving,stopping; int tick; string actionError="",page="home",state="stopped",settingsFeedback="",probeDetails="";
        DateTime pendingUntil=DateTime.MinValue; Task<CommandResult> probeTask;
        Task<string> childOutput,childError;
        readonly LaunchGate chatgptGate=new LaunchGate();
        CancellationTokenSource chatgptCancel;
        void DesktopLog(string message) {
            try {Directory.CreateDirectory(Path.Combine(root,"logs"));File.AppendAllText(Path.Combine(root,"logs","desktop.log"),DateTime.Now.ToString("s")+" "+message+Environment.NewLine,Encoding.UTF8);}catch{}
        }
        string ChildFailure() {
            string detail="";
            if(childOutput!=null&&childOutput.Status==TaskStatus.RanToCompletion)detail=childOutput.Result.Trim();
            if(childError!=null&&childError.Status==TaskStatus.RanToCompletion)detail=(detail+Environment.NewLine+childError.Result.Trim()).Trim();
            string message="Мост завершился при запуске"+(child!=null&&child.HasExited?" (код "+child.ExitCode+")":"")+".";
            if(detail.Length>0) {
                DesktopLog("ERROR Backend output:"+Environment.NewLine+detail);
                string last=detail.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Last();
                message+=" "+(last.Length>2000?last.Substring(last.Length-2000):last);
            }
            else message+=" Проверьте logs/bridge.log; если он пуст, проверьте наличие файлов runtime и блокировку антивирусом.";
            return message;
        }
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,int w,int l);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int v,int size);
        public AppForm(bool previewMode,string output,bool autoStart=false,bool capturePreview=true) {
            preview=previewMode; previewDir=output;
            Text="SmartDNS App Bridge"; Font=new Font("Segoe UI",9); ForeColor=Theme.Text; BackColor=Theme.Bg;
            AutoScaleMode=AutoScaleMode.Dpi; AutoScaleDimensions=new SizeF(96,96);
            FormBorderStyle=FormBorderStyle.Sizable; ClientSize=new Size(1120,790); StartPosition=FormStartPosition.CenterScreen;
            DoubleBuffered=true; MaximizeBox=true; MinimizeBox=true; KeyPreview=true;
            iconOn=LoadIcon("AppBridge.ico"); iconOff=LoadIcon("AppBridgeOff.ico"); if(iconOn!=null) Icon=iconOn;
            Build(); LoadSettings(); LoadStartup();
            if(!preview) SetupTray();
            timer.Interval=500; timer.Tick+=delegate { RefreshState(); }; timer.Start();
            Shown+=delegate { FitToScreen(); if(preview) {if(capturePreview){var capture=new System.Windows.Forms.Timer();capture.Interval=250;capture.Tick+=delegate{capture.Stop();CapturePreview();capture.Dispose();};capture.Start();}} else { RefreshState(); if(autoStart)Hide(); else if(!IsBackendRunning()&&actionError.Length==0)RequireGateway(); try { int v=1; DwmSetWindowAttribute(Handle,20,ref v,4); } catch { } } };
            FormClosing+=OnClosing; FormClosed+=delegate { CancelChatGPT();timer.Stop(); if(tray!=null) { tray.Visible=false; tray.Dispose(); } if(iconOn!=null)iconOn.Dispose(); if(iconOff!=null)iconOff.Dispose(); };
            KeyDown+=delegate(object sender,KeyEventArgs e) { if(e.KeyCode==Keys.Escape) { if(!preview)Hide(); } };
        }
        Icon LoadIcon(string name) { using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) { if(stream==null)return null; using(var icon=new Icon(stream)) return (Icon)icon.Clone(); } }
        SoftButton ButtonAt(Control p,string text,int x,int y,int w,int h,bool primary=false) {
            var b=new SoftButton {Text=text,Location=new Point(x,y),Size=new Size(w,h),Primary=primary}; p.Controls.Add(b); return b;
        }
        void Build() {
            navHome=ButtonAt(this,"Подключение",28,94,158,36); navHome.Quiet=true; navHome.Click+=delegate { ShowPage("home"); };
            navSettings=ButtonAt(this,"Настройки",194,94,138,36); navSettings.Quiet=true; navSettings.Click+=delegate { ShowPage("settings"); };
            navLogs=ButtonAt(this,"Журнал",340,94,120,36); navLogs.Quiet=true; navLogs.Click+=delegate { ShowPage("logs"); };
            home=new Panel {Location=new Point(28,150),Size=new Size(804,510),BackColor=Theme.Bg}; Controls.Add(home);
            overview=new Overview();BuildDashboard();
            settings=new Panel {Location=home.Location,Size=home.Size,BackColor=Theme.Bg,Visible=false}; Controls.Add(settings);
            BuildSettings();
            logsPage=new Panel {Location=home.Location,Size=home.Size,BackColor=Theme.Bg,Visible=false}; Controls.Add(logsPage);
            BuildJournal();
            footer=TypeLabel(this,"",HintPt);versionLabel=TypeLabel(this,"v0.1.10",HintPt);
            versionLabel.TextAlign=ContentAlignment.MiddleRight;
            BuildViewport();
            ShowPage("home");
        }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using(var p=new Pen(Theme.Border)) e.Graphics.DrawRectangle(p,0,0,ClientSize.Width-1,ClientSize.Height-1); }
        void ShowPage(string selected) { page=selected; home.Visible=selected=="home"; settings.Visible=selected=="settings"; logsPage.Visible=selected=="logs";
            navHome.Selected=selected=="home"; navSettings.Selected=selected=="settings"; navLogs.Selected=selected=="logs";
            navHome.Invalidate();navSettings.Invalidate();navLogs.Invalidate(); if(viewport!=null)viewport.AutoScrollPosition=Point.Empty;if(selected=="home")SyncDashboard();if(selected=="logs")RefreshLog();if(selected!="settings")startupFeedback=""; ArrangePages(); }
        string ReadShared(string path) { using(var s=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) using(var r=new StreamReader(s,Encoding.UTF8,true)) return r.ReadToEnd(); }
        Dictionary<string,object> ReadJson(string path) { return json.DeserializeObject(ReadShared(path)) as Dictionary<string,object>; }
        void LoadSettings() {
            try { config=ReadJson(Path.Combine(root,"config.json")); server.Text=Value.Str(config,"gateway_ipv4");
                processes.Text=String.Join(Environment.NewLine,Value.Array(config["processes"]).Select(Convert.ToString).ToArray());
                domains.Text=String.Join(Environment.NewLine,ReadShared(Path.Combine(root,Value.Str(config,"domain_file").Length>0?Value.Str(config,"domain_file"):"domains.txt")).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Split(new[]{'#'})[0].Trim()).Where(x=>x.Length>0).ToArray());
                quic.Checked=config.ContainsKey("block_quic")&&Convert.ToBoolean(config["block_quic"]);
                launchChatGPT.Checked=config.ContainsKey("launch_chatgpt")&&Convert.ToBoolean(config["launch_chatgpt"]);
                overview.Gateway=server.Text; UpdateApps();
            } catch(Exception e){try{Directory.CreateDirectory(Path.Combine(root,"logs"));File.AppendAllText(Path.Combine(root,"logs","desktop.log"),DateTime.Now.ToString("s")+" ERROR settings: "+e+Environment.NewLine,Encoding.UTF8);}catch{}actionError="Не удалось прочитать настройки: "+e.Message; settingsNotice.Text=actionError;}
        }
        void LoadStartup() {
            loadingStartup=true;
            try { startWithWindows.Checked=!preview&&StartupManager.IsEnabled(Application.ExecutablePath); }
            catch(Exception e) {startupError="Не удалось прочитать автозапуск: "+e.Message;DesktopLog("WARNING Startup: "+e.Message);}
            finally {loadingStartup=false;}
        }
        async Task ChangeStartup() {
            if(preview||startupBusy)return;
            bool requested=startWithWindows.Checked;
            startupBusy=true;startWithWindows.Enabled=false;
            try {
                await Task.Run(delegate {StartupManager.SetEnabled(Application.ExecutablePath,requested);});
                startupFeedback=requested?"Автозапуск включён. Bridge откроется в трее при входе в Windows.":"Автозапуск Windows отключён.";
                settingsNotice.ForeColor=Theme.Green;
            } catch(Exception e) {
                loadingStartup=true;startWithWindows.Checked=!requested;loadingStartup=false;
                startupFeedback="Не удалось изменить автозапуск: "+e.Message;settingsNotice.ForeColor=Theme.Amber;
                DesktopLog("WARNING Startup: "+e.Message);
            } finally {startupBusy=false;RefreshState();}
        }
        bool IsBackendRunning() {
            if(preview) return state=="running";
            try { using(var mutex=Mutex.OpenExisting(BackendMutex))return true; } catch(WaitHandleCannotBeOpenedException){return false;} catch(UnauthorizedAccessException){return true;}
        }
        bool ValidStatus(Dictionary<string,object> data) {
            if(data==null||Value.Num(data,"pid")<=0)return false;
            try { var p=Process.GetProcessById((int)Value.Num(data,"pid")); string exe=p.MainModule.FileName;
                return !p.HasExited && (String.Equals(exe,Path.Combine(root,"runtime","pythonw.exe"),StringComparison.OrdinalIgnoreCase)||String.Equals(exe,Path.Combine(root,"runtime","python.exe"),StringComparison.OrdinalIgnoreCase));
            } catch{return false;}
        }
        void UpdateApps() {
            if(preview) return;
            var apps=new Dictionary<string,int>();
            if(config!=null&&config.ContainsKey("processes")) foreach(var name in Value.Array(config["processes"]).Select(Convert.ToString)) {
                int count=0; try { var found=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(name)); count=found.Length; foreach(var p in found)p.Dispose(); } catch { }
                apps[name]=count;
            }
            overview.Apps=apps;
            try { var p=Process.GetProcessesByName("winws").Concat(Process.GetProcessesByName("winws2")).ToArray(); overview.Zapret=p.Length>0; foreach(var x in p)x.Dispose(); } catch { }
        }
        void RefreshState() {
            if(preview||saving)return; tick++;
            bool running=IsBackendRunning(); bool valid=false;
            try { status=ReadJson(Path.Combine(root,"logs","status.json")); valid=ValidStatus(status); } catch {status=null;}
            if(stopping) { state="stopping"; }
            else if(running) {
                if(valid) { state=Value.Str(status,"state"); if(Value.Num(status,"heartbeat")<(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds-8&&state!="stopping")state="unresponsive"; }
                else { state="external"; overview.Message="Остановите другую копию, чтобы включить эту версию."; }
            } else if(busy&&DateTime.Now<pendingUntil&&(child==null||!child.HasExited||
                      (childOutput!=null&&!childOutput.IsCompleted)||(childError!=null&&!childError.IsCompleted))) {state="starting";}
            else {
                if(busy){busy=false;actionError=child!=null&&child.HasExited?ChildFailure():"Мост не подтвердил запуск за 45 секунд. Проверьте журнал.";DesktopLog("ERROR "+actionError);ShowPage("logs");}
                if(actionError.Length==0&&status!=null&&Value.Str(status,"state")=="error"&&Value.Str(status,"message").Length>0)actionError=Value.Str(status,"message");
                state=actionError.Length>0?"error":"stopped";
            }
            if(valid&&state=="running"&&!stopping)busy=false;
            bool own=child!=null&&!child.HasExited&&status!=null&&Value.Num(status,"pid")==child.Id;
            if(chatgptGate.Take(valid&&state=="running"&&!stopping,own)) {
                LaunchChatGPT();
            }
            if(!running&&state!="starting")CancelChatGPT();
            if(valid) {
                var counts=status.ContainsKey("counts")?status["counts"] as Dictionary<string,object>:null;
                overview.Active=(int)Value.Num(status,"active_connections");overview.ViaServer=(int)Value.Num(counts,"gateway");overview.Direct=(int)Value.Num(counts,"direct");
                overview.Errors=(int)Value.Num(counts,"errors");overview.Resets=(int)Value.Num(counts,"resets");
                overview.Recent=status.ContainsKey("recent")?Value.Array(status["recent"]).OfType<Dictionary<string,object>>().ToList():new List<Dictionary<string,object>>();
                overview.Gateway=Value.Str(status,"gateway");
                if(Value.Str(status,"message").Length>0)overview.Message=Value.Str(status,"message");
            } else if(!running)overview.Active=0;
            if(actionError.Length>0)overview.Message=actionError;
            overview.State=state;  overview.ServerStatus=probeOK?"TLS до сервера работает":"Сервер не проверен";
            connect.Text=state=="starting"?"Запуск…":state=="stopping"?"Остановка…":running?"Отключить":"Включить";
            connect.Enabled=!busy&&state!="stopping"; connect.Primary=!running; connect.Invalidate(); SyncDashboard();
            UpdateSettingsState(running);
            footer.Text=(overview.Zapret?"zapret обнаружен":"zapret не обнаружен")+"   ·   Закрытие окна сворачивает приложение в трей";
            if(tray!=null) {tray.Text="SmartDNS App Bridge — "+(state=="running"?"включён":state=="starting"?"запускается":state=="stopping"?"останавливается":"выключен");tray.Icon=state=="running"?iconOn:iconOff;}
            if(tick%10==0)UpdateApps(); if(page=="logs"&&tick%2==0)RefreshLog();
        }
        void UpdateSettingsState(bool running) {
            bool locked=running||busy||saving;
            server.ReadOnly=processes.ReadOnly=domains.ReadOnly=locked;
            server.ForeColor=processes.ForeColor=domains.ForeColor=locked?Theme.ReadOnlyText:Theme.Text;
            quic.Enabled=launchChatGPT.Enabled=save.Enabled=!locked;
            startWithWindows.Enabled=!startupBusy&&startupError.Length==0;
            settingsNotice.Text=startupError.Length>0?startupError:startupFeedback.Length>0?startupFeedback:running?"Мост включён. Автозапуск Windows можно менять; для остальных настроек отключите мост.":settingsFeedback.Length>0?settingsFeedback:"Поддомены учитываются автоматически.";
        }
        async Task<CommandResult> Command(string args,string input=null,int timeout=30000) {
            return await Task.Run(delegate {
                var start=new ProcessStartInfo(Path.Combine(root,"runtime","python.exe"),"-X utf8 \""+Path.Combine(root,"engine","bridge.py")+"\" "+args) {
                    WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,RedirectStandardInput=input!=null};
                using(var p=new Process {StartInfo=start}) {
                    p.Start(); var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
                    if(input!=null){var ascii=new StringBuilder();foreach(char c in input){if(c>127)ascii.Append("\\u").Append(((int)c).ToString("x4"));else ascii.Append(c);}p.StandardInput.Write(ascii.ToString());p.StandardInput.Close();}
                    if(!p.WaitForExit(timeout)) {p.Kill();throw new TimeoutException("Команда не завершилась за отведённое время.");}
                    Task.WaitAll(stdout,stderr); return new CommandResult {Code=p.ExitCode,Output=(stdout.Result+stderr.Result).Trim()};
                }
            });
        }
        async Task Toggle() {
            if(busy||saving)return;
            if(IsBackendRunning()){await StopBackend(false);return;}
            if(!RequireGateway())return;
            CancelChatGPT();overview.AppNotice="";
            actionError="";busy=true;pendingUntil=DateTime.Now.AddSeconds(45);state="starting";connect.Enabled=false;overview.State=state;SyncDashboard();
            try {
                var check=await Command("--check");if(check.Code!=0)throw new Exception(check.Output);
                if(child!=null){child.Dispose();child=null;}
                var info=new ProcessStartInfo(Path.Combine(root,"runtime","python.exe"),"-X utf8 \""+Path.Combine(root,"engine","bridge.py")+"\" --background") {
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
                chatgptCancel=new CancellationTokenSource();
                chatgptGate.Arm(config!=null&&config.ContainsKey("launch_chatgpt")&&Convert.ToBoolean(config["launch_chatgpt"]));
                StartChild(info);
            } catch(Exception e) {CancelChatGPT();actionError=e.Message;DesktopLog("ERROR Startup: "+e);busy=false;pendingUntil=DateTime.MinValue;ShowPage("logs");statusNotice.Text=actionError;}
            RefreshState();
        }
        void CancelChatGPT() {
            chatgptGate.Cancel();
            if(chatgptCancel!=null){chatgptCancel.Cancel();chatgptCancel.Dispose();chatgptCancel=null;}
        }
        async void LaunchChatGPT() {
            var source=chatgptCancel;if(source==null)return;var token=source.Token;
            overview.AppNotice="Запускаем ChatGPT…";SyncDashboard();
            try {
                if(!Value.Array(config["processes"]).Select(Convert.ToString).Any(x=>String.Equals(x,"ChatGPT.exe",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Добавьте ChatGPT.exe в приложения моста или отключите его автозапуск.");
                var launch=ChatGPTLauncher.LaunchAsync(token);
                if(await Task.WhenAny(launch,Task.Delay(20000,token))!=launch) {
                    source.Cancel();throw new TimeoutException("Windows не ответила на запрос запуска ChatGPT. Откройте его вручную.");
                }
                string result=await launch;token.ThrowIfCancellationRequested();
                DesktopLog("INFO "+result);
                if(result!=ChatGPTLauncher.AlreadyRunning) {
                    for(int i=0;i<30&&!ChatGPTLauncher.IsRunning();i++)await Task.Delay(500,token);
                    result=ChatGPTLauncher.IsRunning()?"ChatGPT запущен.":"ChatGPT не появился. Откройте его вручную; мост работает.";
                }
                if(!IsDisposed&&!token.IsCancellationRequested){overview.AppNotice=result;DesktopLog((result.StartsWith("ChatGPT не появился",StringComparison.Ordinal)?"WARNING ":"INFO ")+result);UpdateApps();SyncDashboard();}
            } catch(OperationCanceledException) { }
            catch(Exception e) {
                if(!IsDisposed&&!token.IsCancellationRequested){overview.AppNotice="ChatGPT не запустился — подробности в журнале.";DesktopLog("WARNING ChatGPT: "+e.Message);SyncDashboard();}
                else if(e is TimeoutException&&!IsDisposed){overview.AppNotice=e.Message;DesktopLog("WARNING ChatGPT: "+e.Message);SyncDashboard();}
            }
        }
        void StartChild(ProcessStartInfo info) {
            child=Process.Start(info);childOutput=child.StandardOutput.ReadToEndAsync();childError=child.StandardError.ReadToEndAsync();
            DesktopLog("INFO Backend started, PID "+child.Id);
        }
        async Task<bool> StopBackend(bool forExit) {
            CancelChatGPT();overview.AppNotice="";
            busy=true; stopping=true; state="stopping";overview.State=state;connect.Text="Остановка…";connect.Enabled=false;SyncDashboard();
            try {
                using(var stop=EventWaitHandle.OpenExisting(StopEvent,System.Security.AccessControl.EventWaitHandleRights.Modify))stop.Set();
                for(int i=0;i<80;i++) {if(!IsBackendRunning()){busy=false;stopping=false;actionError="";if(child!=null){child.Dispose();child=null;}return true;} await Task.Delay(500);}
                actionError="Мост ещё завершает работу. Повторите отключение через несколько секунд.";
            } catch(Exception e){actionError="Не удалось остановить мост: "+e.Message;}
            busy=false;stopping=false;RefreshState(); ShowPage("logs");statusNotice.Text=actionError;return false;
        }
        async Task SaveSettings() {
            if(busy||IsBackendRunning())return;
            saving=true;save.Enabled=false;settingsNotice.Text="Сохраняем…";
            try {
                var payload=SettingsPayload();
                var result=await Command("--save-settings",json.Serialize(payload));
                if(result.Code!=0)throw new Exception(result.Output);
                LoadSettings();probeOK=false;actionError="";settingsFeedback="Настройки сохранены.";settingsNotice.Text=settingsFeedback;settingsNotice.ForeColor=Theme.Green;
            } catch(Exception e){settingsFeedback=e.Message;settingsNotice.Text=settingsFeedback;settingsNotice.ForeColor=Theme.Amber;}
            finally{saving=false;save.Enabled=true;}
        }
        Dictionary<string,object> SettingsPayload() {
            return new Dictionary<string,object> { {"gateway_ipv4",server.Text.Trim()}, {"block_quic",quic.Checked}, {"launch_chatgpt",launchChatGPT.Checked},
                {"processes",processes.Lines.Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray()},
                {"domains",domains.Lines.Select(x=>x.Split(new[]{'#'})[0].Trim()).Where(x=>x.Length>0).ToArray()} };
        }
        bool RequireGateway() {
            if(!String.IsNullOrWhiteSpace(Value.Str(config,"gateway_ipv4")))return true;
            settingsFeedback="Укажите публичный IPv4 своего сервера и нажмите «Сохранить».";
            settingsNotice.ForeColor=Theme.Amber;
            settingsNotice.Text=settingsFeedback;
            ShowPage("settings");server.Focus();return false;
        }
        async Task Probe() {
            if(!RequireGateway())return;
            if(probeTask!=null&&!probeTask.IsCompleted)return;
            diagnostic.Enabled=false;diagnostic.Text="Проверяем…";diagnosticOutput.Text="Проверка TLS-соединения с сервером…";
            try { probeTask=Command("--diagnose",null,20000);var result=await probeTask;probeOK=result.Code==0;probeDetails=result.Output;
                diagnosticOutput.Text=probeOK?"Сервер доступен. TLS-сертификат chatgpt.com проверен.":"Сервер недоступен. Подробности проверки — ниже.";
                diagnosticOutput.ForeColor=probeOK?Theme.Green:Theme.Amber;
                if(!probeOK) {logBox.Text=result.Output+Environment.NewLine+Environment.NewLine+ReadLog();statusNotice.Text="Проверка сервера завершилась ошибкой.";}
            } catch(Exception e){probeOK=false;diagnosticOutput.Text=e.Message;diagnosticOutput.ForeColor=Theme.Amber;}
            finally{diagnostic.Enabled=true;diagnostic.Text="Проверить сервер";overview.ServerStatus=probeOK?"TLS до сервера работает":"Сервер не проверен";SyncDashboard();}
        }
        string ReadLog() {
            string desktop="";
            try{string path=Path.Combine(root,"logs","desktop.log");if(File.Exists(path))desktop=ReadShared(path)+Environment.NewLine;}catch{}
            return desktop+ReadEngineLog();
        }
        string ReadEngineLog() {
            try {
                string path=Path.Combine(root,"logs","bridge.log"); using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                    bool truncated=stream.Length>96000; if(truncated)stream.Seek(-96000,SeekOrigin.End);
                    using(var reader=new StreamReader(stream,Encoding.UTF8,true)){ if(truncated)reader.ReadLine(); return reader.ReadToEnd(); }
                }
            }catch(FileNotFoundException){return "";}catch(DirectoryNotFoundException){return "";}catch(Exception e){return "Не удалось прочитать журнал: "+e.Message;}
        }
        void RefreshLog() {
            string text=(probeDetails.Length>0?probeDetails+Environment.NewLine+Environment.NewLine:"")+ReadLog();if(showErrorsOnly)text=String.Join(Environment.NewLine,text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Where(x=>x.Contains("WARNING")||x.Contains("ERROR")).ToArray());
            text=text.Replace("\r\n","\n");
            UpdateEmptyJournal(text);
            if(logBox.Text!=text) {bool bottom=logBox.SelectionStart+logBox.SelectionLength>=logBox.Text.Length-2;logBox.Text=text;if(bottom){logBox.SelectionStart=logBox.Text.Length;logBox.ScrollToCaret();}}
            statusNotice.Text=actionError.Length>0?actionError:(overview.Errors>0||overview.Resets>0?String.Format("Ошибки подключения: {0}   ·   Сбросы после подключения: {1}",overview.Errors,overview.Resets):"");
        }
        void SetupTray() {
            tray=new NotifyIcon {Icon=iconOff??SystemIcons.Application,Text="SmartDNS App Bridge",Visible=true};
            var menu=new ContextMenuStrip {BackColor=Theme.Card,ForeColor=Theme.Text,ShowImageMargin=false};
            menu.Items.Add("Открыть",null,delegate {Restore();});
            menu.Items.Add("Включить / отключить",null,async delegate {Restore();await Toggle();});
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("Выход",null,async delegate {await ExitApp();});
            tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate {Restore();};
        }
        void Restore() {Show();WindowState=FormWindowState.Normal;Activate();}
        void OnClosing(object sender,FormClosingEventArgs e) {if(preview||exiting||e.CloseReason==CloseReason.WindowsShutDown)return;e.Cancel=true;Hide();}
        async Task ExitApp() {
            if(saving||busy||startupBusy){Restore();return;}
            if(IsBackendRunning()) {Restore();if(!await StopBackend(true))return;}
            CancelChatGPT();exiting=true;Close();
        }
        void CapturePreview() {
            if(actionError.Length>0)throw new InvalidOperationException("Settings regression: "+actionError);
            if(processes.Text.Length==0||domains.Text.Length==0)throw new InvalidOperationException("Settings fields did not load");
            // Exercise input/accessibility without calling any bridge action.
            using(var button=new SoftButton {Text="Test",Location=new Point(-500,-500),Size=new Size(80,32),TabStop=false}) {
                Controls.Add(button);int clicks=0;button.Click+=delegate{clicks++;};
                button.PerformClick();button.Enabled=false;button.PerformClick();button.Enabled=true;
                var keyDown=typeof(SoftButton).GetMethod("OnKeyDown",BindingFlags.Instance|BindingFlags.NonPublic);
                var keyUp=typeof(SoftButton).GetMethod("OnKeyUp",BindingFlags.Instance|BindingFlags.NonPublic);
                keyDown.Invoke(button,new object[]{new KeyEventArgs(Keys.Space)});keyUp.Invoke(button,new object[]{new KeyEventArgs(Keys.Space)});
                keyDown.Invoke(button,new object[]{new KeyEventArgs(Keys.Enter)});button.AccessibilityObject.DoDefaultAction();
                if(clicks!=4)throw new InvalidOperationException("Button input regression: "+clicks);
                Controls.Remove(button);
            }
            timer.Stop();overview.State="running";state="running";overview.Gateway="203.0.113.42";overview.ServerStatus="TLS до сервера работает";
            overview.Active=8;overview.ViaServer=126;overview.Direct=41;overview.Apps=new Dictionary<string,int>{{"ChatGPT.exe",5},{"codex.exe",1}};
            overview.Recent=new List<Dictionary<string,object>> {new Dictionary<string,object>{{"host","chatgpt.com"},{"route","GATEWAY"},{"result","ok"},{"time",1792080000}},new Dictionary<string,object>{{"host","auth.openai.com"},{"route","GATEWAY"},{"result","ok"},{"time",1792079997}}};
            connect.Text="Отключить";connect.Primary=false;footer.Text="zapret обнаружен   ·   Закрытие окна сворачивает приложение в трей";
            UpdateSettingsState(true);
            Directory.CreateDirectory(previewDir);ShowPage("home");Render("AppBridge-dashboard.png");
            server.Text="203.0.113.42";ShowPage("settings");Render("AppBridge-settings.png");
            ShowPage("logs");diagnosticOutput.Text="Сервер доступен. TLS-сертификат chatgpt.com проверен.";diagnosticOutput.ForeColor=Theme.Green;
            logBox.Text="2026-10-16 03:42:01 INFO READY v0.1.10\r\n2026-10-16 03:42:03 INFO GATEWAY | host=chatgpt.com\r\n2026-10-16 03:42:04 INFO GATEWAY | host=auth.openai.com\r\n2026-10-16 03:42:05 INFO DIRECT | host=example.com";
            UpdateEmptyJournal(logBox.Text);Render("AppBridge-journal.png");exiting=true;Close();
        }
        void Render(string name) {SyncDashboard();Invalidate(true);Update();Application.DoEvents();using(var bitmap=new Bitmap(Width,Height)) {using(var g=Graphics.FromImage(bitmap))g.CopyFromScreen(Location,Point.Empty,Size);bitmap.Save(Path.Combine(previewDir,name),System.Drawing.Imaging.ImageFormat.Png);}}

    }
    static class Program {
        static bool IsAdministrator() {
            using(var identity=WindowsIdentity.GetCurrent())return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        [STAThread] public static int Main(string[] args) {
            bool preview=args.Length==2&&args[0]=="--preview";
            if(!preview&&Environment.OSVersion.Platform!=PlatformID.Win32NT){Console.Error.WriteLine("Windows x64 required.");return 1;}
            Mutex single=null;
            try {
                if(!preview&&!IsAdministrator()) {
                    if(args.Contains("--elevated"))throw new InvalidOperationException("Windows не предоставила права администратора. Для запуска WinDivert нужны повышенные права.");
                    try {
                        using(var elevated=Process.Start(new ProcessStartInfo(Application.ExecutablePath,args.Contains("--autostart")?"--elevated --autostart":"--elevated") {
                            UseShellExecute=true,Verb="runas",WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory})){}
                        return 0;
                    } catch(System.ComponentModel.Win32Exception e) {
                        if(e.NativeErrorCode!=1223)throw;
                        MessageBox.Show("Запуск отменён. App Bridge нужны права администратора для работы WinDivert.","SmartDNS App Bridge",MessageBoxButtons.OK,MessageBoxIcon.Information);
                        return 1;
                    }
                }
                if(!preview) {bool created;single=new Mutex(false,@"Global\SmartDNS.AppBridge.Desktop.v01",out created);if(!created){if(args.Contains("--autostart"))return 0;MessageBox.Show("App Bridge уже открыт. Найдите значок в трее.","SmartDNS App Bridge",MessageBoxButtons.OK,MessageBoxIcon.Information);return 0;}}
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new AppForm(preview,preview?args[1]:null,args.Contains("--autostart")));return 0;
            } catch(Exception e){if(preview){Console.Error.WriteLine(e);return 1;}MessageBox.Show("Не удалось открыть App Bridge.\n\n"+e.Message,"SmartDNS App Bridge",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
            finally{if(single!=null)single.Dispose();}
        }
    }
}
