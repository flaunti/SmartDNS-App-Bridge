using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SmartDNS {
    partial class AppForm {
        Label versionLabel;
        Panel viewport;
        TableLayoutPanel options;
        bool arranging,settingsLayoutQueued;
        const int BodyPt=11,HintPt=10;
        int Px(float logical) {return (int)Math.Round(logical*DeviceDpi/96f);}
        void FitToScreen() {
            var a=Screen.FromControl(this).WorkingArea;
            MinimumSize=new Size(Math.Min(Px(640),a.Width),Math.Min(Px(420),a.Height));
            Size=new Size(Math.Min(Px(1120),a.Width-8),Math.Min(Px(820),a.Height-8));
            Location=new Point(a.Left+(a.Width-Width)/2,a.Top+(a.Height-Height)/2);
            ArrangePages();
        }
        void BuildViewport() {
            brand=TypeLabel(this,"SmartDNS",15,true);
            brandIcon=new PictureBox {BackColor=Theme.Bg,TabStop=false};Controls.Add(brandIcon);
            brandIcon.Paint+=delegate(object sender,PaintEventArgs e) {
                e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Theme.BridgeMark(e.Graphics,0,0,Math.Min(brandIcon.Width,brandIcon.Height));
            };
            foreach(var b in new[]{navHome,navSettings,navLogs})b.Font=new Font("Segoe UI",BodyPt);
            footer.Font=new Font("Segoe UI",HintPt);versionLabel.Font=footer.Font;
            viewport=new Panel {AutoScroll=true,BackColor=Theme.Bg};Controls.Add(viewport);
            viewport.Controls.AddRange(new Control[]{home,settings,logsPage});
            // The navigation, footer and OS caption remain reachable while a short window scrolls.
            ClientSizeChanged+=delegate{ArrangePages();};
            DpiChanged+=delegate{BeginInvoke((Action)ArrangePages);};
        }
        void ArrangePages() {
            if(viewport==null||arranging||WindowState==FormWindowState.Minimized)return;
            arranging=true;
            try {
                int pad=Px(24),gap=Px(6),fh=Math.Max(Px(24),footer.Font.Height+Px(6)),w=ClientSize.Width;
                int navWidth=0;
                foreach(var b in new[]{navHome,navSettings,navLogs})navWidth+=ButtonWidth(b)+gap;
                int x=w-pad-navWidth+gap,y=Px(14),nh=ButtonHeight(navHome);
                brandIcon.SetBounds(pad,y+(nh-Px(26))/2,Px(26),Px(26));brand.SetBounds(brandIcon.Right+Px(8),y,Math.Max(1,x-brandIcon.Right-Px(16)),nh);
                brand.Text=brand.Width>=TextRenderer.MeasureText("SmartDNS App Bridge",brand.Font).Width?"SmartDNS App Bridge":"SmartDNS";
                brand.Visible=brandIcon.Visible=x>Px(210);
                foreach(var b in new[]{navHome,navSettings,navLogs}) {b.SetBounds(x,y,ButtonWidth(b),nh);x=b.Right+gap;}
                int bottom=ClientSize.Height-fh-Px(8);
                footer.SetBounds(pad,bottom,Math.Max(1,w-2*pad-Px(82)),fh);versionLabel.SetBounds(w-pad-Px(80),bottom,Px(80),fh);
                y+=nh+Px(16);viewport.SetBounds(pad,y,Math.Max(1,w-2*pad),Math.Max(1,bottom-y-Px(10)));
                int full=Math.Max(1,viewport.Width),h=viewport.Height;
                Panel active=page=="settings"?settings:page=="logs"?logsPage:home;
                // Measure at the available width first. Reserve a scrollbar only if it is needed.
                int target=MeasurePage(full,h);
                if(target>h){full=Math.Max(1,full-SystemInformation.VerticalScrollBarWidth);target=MeasurePage(full,h);}
                var pos=viewport.AutoScrollPosition;
                active.SetBounds(0,Math.Max(Math.Min(0,h-target),pos.Y),full,target);
                viewport.AutoScrollMinSize=new Size(0,target);
            } finally {arranging=false;}
        }
        int MeasurePage(int width,int height) {
            if(page=="home")return LayoutDashboard(width,height);
            if(page=="logs")return LayoutJournal(width,height);
            settings.Width=width;
            int y=Header(settingsTitle,settingsDescription,width);
            // Give available height to the domain and process editors, within a useful range.
            options.Location=new Point(0,y);options.Width=width;options.PerformLayout();
            int overhead=options.Height-processes.Parent.Height;
            int listHeight=Math.Max(Px(100),Math.Min(Px(230),height-y-overhead-Px(4)));
            if(processes.Parent.Height!=listHeight||domains.Parent.Height!=listHeight){
                options.SuspendLayout();
                processes.Parent.Height=domains.Parent.Height=listHeight;
                options.ResumeLayout(true);
            }
            return options.Bottom+Px(2);
        }
        Label Caption(string text,int pt,bool bold=false) {
            return new Label {Text=text,AutoSize=true,UseMnemonic=false,UseCompatibleTextRendering=false,
                Font=new Font("Segoe UI",pt,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=bold?Theme.Text:Theme.Muted,
                BackColor=Theme.Bg,Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=new Padding(0)};
        }
        void Cell(Control c,int col,int row,int span,int top,int bottom) {
            c.Margin=new Padding(0,top,0,bottom);options.Controls.Add(c,col,row);
            if(span>1)options.SetColumnSpan(c,span);
        }
        TextBox Input(bool multi) {
            var box=new TextBox {Multiline=multi,AcceptsReturn=multi,BorderStyle=BorderStyle.None,Dock=DockStyle.Fill,
                BackColor=Theme.Bg,ForeColor=Theme.Text,Font=new Font("Segoe UI",BodyPt),
                WordWrap=false,ScrollBars=ScrollBars.None};
            var panel=new Panel {Height=multi?132:46,Padding=new Padding(12,10,12,8),Dock=DockStyle.Top,BackColor=Theme.Bg};
            panel.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(Theme.Border))e.Graphics.DrawRectangle(pen,0,0,panel.Width-1,panel.Height-1);};
            if(multi) {
                EventHandler update=delegate{
                    if(box.ClientSize.Height<1)return;
                    var bars=box.Lines.Length*box.Font.Height>box.ClientSize.Height?ScrollBars.Vertical:ScrollBars.None;
                    if(box.ScrollBars!=bars)box.ScrollBars=bars;
                };
                box.TextChanged+=update;box.SizeChanged+=update;box.FontChanged+=update;
            }
            panel.Controls.Add(box);return box;
        }
        SoftCheckBox Option(string text) {
            return new SoftCheckBox {Text=text,Font=new Font("Segoe UI",BodyPt),AutoSize=true,Anchor=AnchorStyles.Left|AnchorStyles.Right};
        }
        void BuildSettings() {
            options=new TableLayoutPanel {AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=3,RowCount=12,
                GrowStyle=TableLayoutPanelGrowStyle.FixedSize,Padding=new Padding(18,14,18,14),BackColor=Theme.Card};
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,28));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            for(int i=0;i<options.RowCount;i++)options.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settings.Controls.Add(options);
            settingsTitle=TypeLabel(settings,"Настройки подключения",19,true);
            settingsDescription=TypeLabel(settings,"Выберите приложения и домены, которые будут работать через ваш сервер.",HintPt);
            Cell(Caption("Адрес сервера",BodyPt,true),0,2,1,0,6);
            Cell(Caption("Транспорт",BodyPt,true),2,2,1,0,6);
            server=Input(false);Cell(server.Parent,0,3,1,0,0);
            quic=Option("Предпочитать TCP");Cell(quic,2,3,1,0,0);
            Cell(Caption("Отключать QUIC только для выбранных приложений",HintPt),2,4,1,5,14);
            Cell(Caption("Приложения",BodyPt,true),0,5,1,0,6);Cell(Caption("Домены через сервер",BodyPt,true),2,5,1,0,6);
            processes=Input(true);domains=Input(true);
            Cell(processes.Parent,0,6,1,0,0);Cell(domains.Parent,2,6,1,0,0);
            Cell(Caption("По одному имени .exe на строку",HintPt),0,7,1,6,20);
            Cell(Caption("Домены должны быть разрешены и на VPS",HintPt),2,7,1,6,20);
            startWithWindows=Option("Запускать с Windows");launchChatGPT=Option("Запускать ChatGPT при подключении");
            Cell(Caption("Запуск",BodyPt,true),0,8,3,1,5);Cell(startWithWindows,0,9,1,0,0);Cell(launchChatGPT,2,9,1,0,0);
            startWithWindows.CheckedChanged+=async delegate{if(!loadingStartup)await ChangeStartup();};
            Cell(Caption("Сохраняется сразу · запуск в трей",HintPt),0,10,1,5,16);
            Cell(Caption("После готовности моста, без повторного запуска",HintPt),2,10,1,5,16);
            settingsNotice=Caption("",HintPt);Cell(settingsNotice,0,11,1,6,8);
            save=new SoftButton {Text="Сохранить",Primary=true,Size=new Size(170,44),Anchor=AnchorStyles.Right,Font=new Font("Segoe UI",BodyPt)};
            Cell(save,2,11,1,4,8);save.Click+=async delegate{await SaveSettings();};
            options.AutoSize=false;
            options.Layout+=delegate {int preferred=options.GetPreferredSize(new Size(options.Width,0)).Height;
                if(preferred>0&&preferred!=options.Height)options.Height=preferred;};
            options.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(Theme.Border))e.Graphics.DrawRectangle(pen,0,0,options.Width-1,options.Height-1);};
            foreach(Control c in options.Controls)if(c is Label||c is SoftCheckBox||c is SoftButton)c.BackColor=Theme.Card;
            options.SizeChanged+=delegate {
                if(arranging||settingsLayoutQueued||page!="settings"||!IsHandleCreated)return;
                settingsLayoutQueued=true;
                BeginInvoke((Action)delegate {settingsLayoutQueued=false;if(!IsDisposed&&page=="settings")ArrangePages();});
            };
            options.PerformLayout();
        }
    }
}
