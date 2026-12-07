// All three pages measure native text in points. Resizing changes the layout, not the type size.
using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;

namespace SmartDNS {
    partial class AppForm {
        Label brand,settingsTitle,settingsDescription,homeTitle,homeDescription,journalTitle,journalDescription;
        PictureBox brandIcon;
        Panel hero,appsCard,recentCard,probeCard,eventsCard;
        readonly Panel[] metrics=new Panel[3];
        readonly Label[] metricValues=new Label[3],metricNames=new Label[3];
        Label stateTitle,stateInfo,serverLine,appsTitle,appsBody,recentTitle,recentBody;
        Label probeTitle,eventsTitle,emptyTitle,emptyHelp;
        SoftButton journalLink,folderButton;

        Label TypeLabel(Control parent,string text,int points,bool bold=false) {
            var l=new Label {Text=text,UseMnemonic=false,AutoSize=false,UseCompatibleTextRendering=false,
                Font=new Font("Segoe UI",points,bold?FontStyle.Bold:FontStyle.Regular),BackColor=parent.BackColor,
                ForeColor=bold?Theme.Text:Theme.Muted,TextAlign=ContentAlignment.MiddleLeft};
            parent.Controls.Add(l);return l;
        }
        Panel Card(Control parent) {
            var p=new Panel {BackColor=Theme.Card};
            p.Paint+=delegate(object sender,PaintEventArgs e){using(var pen=new Pen(Theme.Border))e.Graphics.DrawRectangle(pen,0,0,p.Width-1,p.Height-1);};
            parent.Controls.Add(p);return p;
        }
        int Place(Label label,int x,int y,int width) {
            width=Math.Max(1,width);
            int h=Math.Max(label.Font.Height,label.GetPreferredSize(new Size(width,0)).Height)+Px(2);
            label.SetBounds(x,y,width,h);return label.Bottom;
        }
        int Header(Label title,Label description,int w) {
            int y=Place(title,0,0,w);
            return Place(description,0,y+Px(3),w)+Px(16);
        }
        int ButtonWidth(SoftButton b) {return TextRenderer.MeasureText(b.Text,b.Font).Width+Px(26);}
        int ButtonHeight(SoftButton b) {return Math.Max(Px(38),b.Font.Height+Px(14));}
        SoftButton ActionButton(Control p,string caption,bool primary=false) {
            var b=ButtonAt(p,caption,0,0,150,40,primary);b.BackColor=p.BackColor;b.Font=new Font("Segoe UI",BodyPt);return b;
        }
        void BuildDashboard() {
            homeTitle=TypeLabel(home,"Подключение",19,true);
            homeDescription=TypeLabel(home,"Состояние моста и маршруты приложений.",HintPt);
            hero=Card(home);stateTitle=TypeLabel(hero,"Мост выключен",16,true);
            stateInfo=TypeLabel(hero,"",BodyPt);serverLine=TypeLabel(hero,"",HintPt);
            connect=ActionButton(hero,"Включить",true);connect.Click+=async delegate{await Toggle();};
            string[] names={"Активные соединения","Через сервер","Напрямую"};
            for(int i=0;i<3;i++){metrics[i]=Card(home);metricNames[i]=TypeLabel(metrics[i],names[i],HintPt);
                metricValues[i]=TypeLabel(metrics[i],"0",18,true);}
            metricValues[1].ForeColor=Theme.Purple;
            appsCard=Card(home);appsTitle=TypeLabel(appsCard,"Приложения",13,true);appsBody=TypeLabel(appsCard,"",BodyPt);
            recentCard=Card(home);recentTitle=TypeLabel(recentCard,"Последние соединения",13,true);recentBody=TypeLabel(recentCard,"",BodyPt);
            journalLink=ActionButton(recentCard,"Открыть журнал");journalLink.Click+=delegate{ShowPage("logs");};
            SyncDashboard();
        }
        void SyncDashboard() {
            bool run=overview.State=="running",start=overview.State=="starting",stop=overview.State=="stopping",external=overview.State=="external";
            bool error=overview.State=="unresponsive"||overview.State=="error";
            stateTitle.Text=external?"Другая копия запущена":run?"Мост включён":start?"Запускаем мост":stop?"Отключаем мост":error?"Нужно внимание":"Мост выключен";
            stateTitle.ForeColor=run?Theme.Green:error||external?Theme.Amber:Theme.Text;
            stateInfo.Text=run?(overview.AppNotice.Length>0?overview.AppNotice:"Выбранные приложения используют ваш сервер."):external?"Завершите другую копию моста, чтобы включить эту.":start?"Подготавливаем подключение…":stop?"Завершаем соединения…":error?"Подробности ошибки доступны в журнале.":"Включите мост, чтобы направить выбранные домены через сервер.";
            serverLine.Text="Сервер: "+(overview.Gateway.Length==0?"не настроен":overview.Gateway)+"   ·   "+overview.ServerStatus;
            int[] n={overview.Active,overview.ViaServer,overview.Direct};
            for(int i=0;i<n.Length;i++)metricValues[i].Text=n[i].ToString("N0");
            appsBody.Text=String.Join(Environment.NewLine,overview.Apps.Select(k=>k.Key+"   ·   "+(k.Value>0?"Запущен":"Не запущен")));
            if(appsBody.Text.Length==0)appsBody.Text="Список приложений пока пуст.";
            var rows=overview.Recent.Where(x=>Value.Str(x,"result")!="canceled").Take(2).Select(x=>{
                var route=Value.Str(x,"route");var host=Value.Str(x,"host");double t=Value.Num(x,"time");
                return (t>0?Value.LocalTime(t).ToString("HH:mm:ss")+"   ":"")+(host.Length==0?"Без SNI":host)+"   ·   "+
                  (Value.Str(x,"result")=="error"?"Ошибка":route=="GATEWAY"?"Через сервер":route=="DIRECT"?"Напрямую":"Сброс");});
            recentBody.Text=String.Join(Environment.NewLine,rows);
            if(recentBody.Text.Length==0)recentBody.Text=run?"Здесь появятся новые HTTPS-соединения выбранных приложений.":"После включения моста здесь появятся домены и их маршруты.";
            if(page=="home"&&viewport!=null)ArrangePages();
        }
        int LayoutDashboard(int w,int available) {
            int inset=Px(18),gap=Px(12),y=Header(homeTitle,homeDescription,w);
            int bw=Math.Max(Px(132),ButtonWidth(connect)),inner=w-2*inset;
            int b=Place(stateTitle,inset,inset,inner-bw-gap);
            b=Place(stateInfo,inset,b+Px(5),inner-bw-gap);
            connect.SetBounds(w-inset-bw,inset,bw,ButtonHeight(connect));
            b=Place(serverLine,inset,Math.Max(connect.Bottom,b)+Px(14),inner);
            hero.SetBounds(0,y,w,b+inset);y=hero.Bottom+gap;
            int valueTop=0;
            for(int i=0;i<3;i++) {
                int left=i*(w+gap)/3,right=(i+1)*(w+gap)/3-gap,mw=right-left;
                int yy=Place(metricNames[i],inset,inset,mw-2*inset);
                valueTop=Math.Max(valueTop,yy);
                metrics[i].SetBounds(left,y,mw,metrics[i].Height);
            }
            int mh=0;
            for(int i=0;i<3;i++)mh=Math.Max(mh,Place(metricValues[i],inset,valueTop+Px(4),metrics[i].Width-2*inset)+inset);
            foreach(var m in metrics)m.Height=mh;y+=mh+gap;
            bool stacked=w<Px(760);int aw=stacked?w:(w-gap)*42/100,rw=stacked?w:w-gap-aw;
            b=Place(appsTitle,inset,inset,aw-2*inset);
            int ah=Place(appsBody,inset,b+gap,aw-2*inset)+inset;appsCard.SetBounds(0,y,aw,ah);
            b=Place(recentTitle,inset,inset,rw-2*inset);
            b=Place(recentBody,inset,b+gap,rw-2*inset);
            journalLink.SetBounds(inset,b+gap,ButtonWidth(journalLink),ButtonHeight(journalLink));
            int rh=journalLink.Bottom+inset;
            recentCard.SetBounds(stacked?0:aw+gap,stacked?appsCard.Bottom+gap:y,rw,rh);
            if(!stacked){appsCard.Height=recentCard.Height=Math.Max(ah,rh);}
            return Math.Max(available,recentCard.Bottom+Px(2));
        }
        void BuildJournal() {
            journalTitle=TypeLabel(logsPage,"Журнал и диагностика",19,true);
            journalDescription=TypeLabel(logsPage,"Проверка сервера, маршруты и ошибки подключения.",HintPt);
            probeCard=Card(logsPage);probeTitle=TypeLabel(probeCard,"Диагностика сервера",13,true);
            diagnosticOutput=TypeLabel(probeCard,"Сервер пока не проверен.",BodyPt);
            diagnostic=ActionButton(probeCard,"Проверить сервер"); diagnostic.Click+=async delegate{await Probe();};
            eventsCard=Card(logsPage);eventsTitle=TypeLabel(eventsCard,"События",13,true);
            logsFilter=ActionButton(eventsCard,"Все события");logsFilter.Click+=delegate{
                showErrorsOnly=!showErrorsOnly;logsFilter.Text=showErrorsOnly?"Только ошибки":"Все события";logsFilter.Selected=showErrorsOnly;RefreshLog();ArrangePages();};
            copyLogs=ActionButton(eventsCard,"Копировать");copyLogs.Click+=delegate{
                try {if(logBox.TextLength>0)Clipboard.SetText(logBox.Text);}catch(Exception e){statusNotice.Text=e.Message;}};
            folderButton=ActionButton(eventsCard,"Папка логов");folderButton.Click+=delegate{
                try{Directory.CreateDirectory(Path.Combine(root,"logs"));Process.Start(new ProcessStartInfo(Path.Combine(root,"logs")){UseShellExecute=true});}catch(Exception e){statusNotice.Text=e.Message;}};
            logBox=new RichTextBox {Multiline=true,ReadOnly=true,DetectUrls=false,BorderStyle=BorderStyle.None,WordWrap=true,
                ScrollBars=RichTextBoxScrollBars.Vertical,BackColor=Theme.Card,ForeColor=Theme.Text,Font=new Font("Consolas",11),TabStop=true};
            eventsCard.Controls.Add(logBox);
            emptyTitle=TypeLabel(eventsCard,"Событий пока нет",13,true);emptyHelp=TypeLabel(eventsCard,"Включите мост и откройте одно из выбранных приложений.",HintPt);
            emptyTitle.TextAlign=emptyHelp.TextAlign=ContentAlignment.MiddleCenter;
            statusNotice=TypeLabel(logsPage,"",HintPt);statusNotice.ForeColor=Theme.Amber;
            statusNotice.TextChanged+=delegate{if(page=="logs")ArrangePages();};
            diagnosticOutput.TextChanged+=delegate{if(page=="logs")ArrangePages();};
            UpdateEmptyJournal("");
        }
        void UpdateEmptyJournal(string text) {
            bool empty=String.IsNullOrWhiteSpace(text);
            emptyTitle.Text=showErrorsOnly?"Ошибок нет":"Событий пока нет";
            emptyHelp.Text=showErrorsOnly?"В журнале нет предупреждений и ошибок.":"Включите мост и откройте одно из выбранных приложений.";
            emptyTitle.Visible=emptyHelp.Visible=empty;logBox.Visible=!empty;copyLogs.Enabled=!empty;
        }
        int LayoutJournal(int w,int available) {
            int inset=Px(18),gap=Px(12),inner=w-2*inset,y=Header(journalTitle,journalDescription,w);
            int bw=ButtonWidth(diagnostic),b=Place(probeTitle,inset,inset,inner-bw-gap);
            b=Place(diagnosticOutput,inset,b+Px(4),inner-bw-gap);
            diagnostic.SetBounds(w-inset-bw,inset,bw,ButtonHeight(diagnostic));
            probeCard.SetBounds(0,y,w,Math.Max(b,diagnostic.Bottom)+inset);y=probeCard.Bottom+gap;
            var actions=new[]{logsFilter,copyLogs,folderButton};int bar=actions.Sum(a=>ButtonWidth(a))+2*Px(6);
            bool wrap=bar+TextRenderer.MeasureText(eventsTitle.Text,eventsTitle.Font).Width+gap>inner;
            int lineY=inset,tx=wrap?inset:w-inset-bar;
            b=Place(eventsTitle,inset,inset,wrap?inner:inner-bar-gap);
            if(wrap)lineY=b+Px(8);
            foreach(var action in actions){
                int aw=ButtonWidth(action);
                if(tx+aw>w-inset+1){lineY+=ButtonHeight(action)+Px(6);tx=inset;}
                action.SetBounds(tx,lineY,aw,ButtonHeight(action));tx+=aw+Px(6);
            }
            b=Math.Max(b,folderButton.Bottom)+gap;
            int notice=String.IsNullOrEmpty(statusNotice.Text)?0:statusNotice.GetPreferredSize(new Size(w,0)).Height+gap;
            int h=Math.Max(b+Px(130)+inset,available-y-notice);
            eventsCard.SetBounds(0,y,w,h);
            logBox.SetBounds(inset,b,inner,h-b-inset);
            int center=b+(h-b-inset)/2;
            int eb=Place(emptyTitle,inset,center-emptyTitle.Font.Height,inner);
            Place(emptyHelp,inset,eb+Px(4),inner);
            statusNotice.Visible=notice>0;if(notice>0)Place(statusNotice,0,eventsCard.Bottom+Px(6),w);
            return Math.Max(available,notice==0?eventsCard.Bottom:statusNotice.Bottom);
        }
    }
}
