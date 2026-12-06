using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SmartDNS {
    partial class AppForm {
        Label versionLabel;
        Panel viewport;
        TableLayoutPanel options;
        bool arranging;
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
                int pad=Px(24),gap=Px(8),x=pad,fh=Math.Max(Px(25),footer.Font.Height+Px(6));
                foreach(var b in new[]{navHome,navSettings,navLogs}) {
                    int w=TextRenderer.MeasureText(b.Text,b.Font).Width+Px(40);
                    b.SetBounds(x,Px(15),w,Math.Max(Px(40),b.Font.Height+Px(14)));x+=w+gap;
                }
                int end=Px(88),bottom=ClientSize.Height-fh-Px(8);
                footer.SetBounds(pad,bottom,Math.Max(1,ClientSize.Width-2*pad-end),fh);
                versionLabel.SetBounds(ClientSize.Width-pad-end,bottom,end,fh);
                int y=navHome.Bottom+Px(20);
                viewport.SetBounds(pad,y,Math.Max(1,ClientSize.Width-2*pad),Math.Max(1,bottom-y-Px(10)));
                // Reserve scrollbar space so wrapping is stable when the page begins to scroll.
                int wPage=Math.Max(Px(540),viewport.Width-SystemInformation.VerticalScrollBarWidth);
                var pos=viewport.AutoScrollPosition;
                if(page=="settings") {
                    settings.SetBounds(pos.X,pos.Y,wPage,Math.Max(Px(50),options.Height));
                    options.Width=wPage;options.PerformLayout();settings.Height=options.Height;
                } else if(page=="logs") {
                    int w=Math.Max(Px(805),wPage),h=Math.Max(Px(510),viewport.Height);
                    logsPage.SetBounds(pos.X,pos.Y,w,h);
                    diagnosticOutput.Width=w;logBox.SetBounds(0,Px(188),w,h-Px(230));
                    statusNotice.SetBounds(0,h-Px(32),w,Px(30));
                } else {
                    int w=Math.Min(wPage,Math.Max(Px(804),(int)(viewport.Height*804f/510)));
                    w=Math.Max(w,Px(690));int h=(int)Math.Round(w*510f/804);
                    home.SetBounds(pos.X+Math.Max(0,(wPage-w)/2),pos.Y,w,h);
                    overview.Size=home.Size;
                    connect.SetBounds(w*584/804,h*52/510,w*194/804,h*49/510);
                    var journal=overview.Controls.OfType<SoftButton>().First(b=>b!=connect);
                    journal.SetBounds(w*664/804,h*403/510,w*118/804,h*25/510);
                }
            } finally {arranging=false;}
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
                BackColor=Theme.Card,ForeColor=Theme.Text,Font=new Font("Segoe UI",BodyPt),
                WordWrap=false,ScrollBars=ScrollBars.None};
            var panel=new Panel {Height=multi?132:46,Padding=new Padding(12,10,12,8),Dock=DockStyle.Top,BackColor=Theme.Card};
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
            options=new TableLayoutPanel {AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=3,RowCount=11,
                GrowStyle=TableLayoutPanelGrowStyle.FixedSize,Padding=new Padding(1),BackColor=Theme.Bg};
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,28));
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            for(int i=0;i<options.RowCount;i++)options.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            settings.Controls.Add(options);
            Cell(Caption("Настройки подключения",19,true),0,0,3,0,4);
            Cell(Caption("Настройки подключения применяются при следующем включении моста.",HintPt),0,1,3,0,20);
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
            Cell(startWithWindows,0,8,1,0,0);Cell(launchChatGPT,2,8,1,0,0);
            startWithWindows.CheckedChanged+=async delegate{if(!loadingStartup)await ChangeStartup();};
            Cell(Caption("Сохраняется сразу · запуск в трей",HintPt),0,9,1,5,16);
            Cell(Caption("После готовности моста, без повторного запуска",HintPt),2,9,1,5,16);
            settingsNotice=Caption("",HintPt);Cell(settingsNotice,0,10,1,6,8);
            save=new SoftButton {Text="Сохранить",Primary=true,Size=new Size(170,44),Anchor=AnchorStyles.Right,Font=new Font("Segoe UI",BodyPt)};
            Cell(save,2,10,1,4,8);save.Click+=async delegate{await SaveSettings();};
            options.Dock=DockStyle.Top;
            options.SizeChanged+=delegate{if(settings.Height!=options.Height)settings.Height=options.Height;};
            options.PerformLayout();
        }
    }
}
