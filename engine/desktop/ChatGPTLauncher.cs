// .NET Framework 4.8. Use the desktop Explorer's Shell object, not the elevated
// process's Shell.Application. See Microsoft's Execute-in-Explorer technique:
// https://devblogs.microsoft.com/oldnewthing/20131118-00/?p=2643
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace SmartDNS {
    class LaunchGate {
        bool armed;
        public void Arm(bool enabled) {armed=enabled;}
        public void Cancel() {armed=false;}
        public bool Take(bool ready,bool owned) {
            if(!armed||!ready||!owned)return false;
            armed=false;return true;
        }
    }
    class AppEntry {
        public string Name,Target;
        public AppEntry(string name,string target){Name=name;Target=target;}
    }
    static class ChatGPTLauncher {
        public const string AlreadyRunning="ChatGPT уже открыт — перезапустите его для новых соединений.";
        public static bool IsRunning() {
            int session;using(var current=Process.GetCurrentProcess())session=current.SessionId;
            var processes=Process.GetProcessesByName("ChatGPT");
            try {
                foreach(var p in processes)try {if(!p.HasExited&&p.SessionId==session)return true;}catch(InvalidOperationException){}
                return false;
            } finally {foreach(var p in processes)p.Dispose();}
        }
        public static string SelectTarget(IEnumerable<AppEntry> entries) {
            var all=entries.Where(x=>!String.IsNullOrWhiteSpace(x.Target)&&
                (String.Equals(x.Name,"ChatGPT",StringComparison.OrdinalIgnoreCase)||IsOfficial(x.Target)))
                .GroupBy(x=>x.Target,StringComparer.OrdinalIgnoreCase).Select(x=>x.First()).ToArray();
            var official=all.Where(x=>IsOfficial(x.Target)).ToArray();
            var candidates=official.Length>0?official:all;
            if(candidates.Length==0)throw new InvalidOperationException("ChatGPT не найден среди установленных приложений Windows. Установите приложение ChatGPT и повторите включение моста.");
            if(candidates.Length>1)throw new InvalidOperationException("Найдено несколько приложений ChatGPT. Откройте нужное вручную; мост уже работает.");
            string target=candidates[0].Target;
            // AppsFolder paths are AUMIDs for Store apps; Win32 items may be paths.
            return System.IO.Path.IsPathRooted(target)?target:@"shell:AppsFolder\"+target;
        }
        static bool IsOfficial(string target) {
            return target!=null&&target.StartsWith("OpenAI.ChatGPT-",StringComparison.OrdinalIgnoreCase)&&target.Contains("!");
        }
        public static Task<string> LaunchAsync(CancellationToken cancellation) {
            var result=new TaskCompletionSource<string>();
            // Observe faults even if Explorer outlives the UI timeout.
            result.Task.ContinueWith(t=>GC.KeepAlive(t.Exception),TaskContinuationOptions.OnlyOnFaulted);
            var worker=new Thread(delegate() {
                try {result.SetResult(Launch(cancellation));}
                catch(OperationCanceledException){result.SetCanceled();}
                catch(Exception e){result.SetException(e);}
            });
            worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();return result.Task;
        }
        static string Launch(CancellationToken cancellation) {
            cancellation.ThrowIfCancellationRequested();
            if(IsRunning())return AlreadyRunning;
            var com=new List<object>();
            try {
                object windows=Keep(com,Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))));
                object location=null,root=null;int hwnd;
                object desktop=Keep(com,((dynamic)windows).FindWindowSW(ref location,ref root,8,out hwnd,1));
                if(desktop==null)throw new InvalidOperationException("Не удалось связаться с рабочим столом Windows. Откройте ChatGPT вручную.");
                Guid service=new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"),browserId=typeof(IShellBrowser).GUID;
                object browserObject;((IShellServiceProvider)desktop).QueryService(ref service,ref browserId,out browserObject);Keep(com,browserObject);
                var browser=(IShellBrowser)browserObject;IntPtr desktopWindow;browser.GetWindow(out desktopWindow);
                CheckUnelevated(desktopWindow);
                IShellView view;browser.QueryActiveShellView(out view);Keep(com,view);
                Guid dispatchId=new Guid("00020400-0000-0000-C000-000000000046");object background;
                view.GetItemObject(0,ref dispatchId,out background);Keep(com,background);
                object shell=Keep(com,((dynamic)background).Application);
                object folder=Keep(com,((dynamic)shell).NameSpace("shell:::{4234d49b-0245-4df3-b780-3893943456e1}"));
                if(folder==null)throw new InvalidOperationException("Windows не предоставила список установленных приложений.");
                object items=Keep(com,((dynamic)folder).Items());
                int count=((dynamic)items).Count;var entries=new List<AppEntry>();
                for(int i=0;i<count;i++) {
                    cancellation.ThrowIfCancellationRequested();
                    object item=((dynamic)items).Item(i);
                    try {entries.Add(new AppEntry((string)((dynamic)item).Name,(string)((dynamic)item).Path));}
                    finally {Release(item);}
                }
                string target=SelectTarget(entries);
                cancellation.ThrowIfCancellationRequested();
                if(IsRunning())return AlreadyRunning;
                CheckUnelevated(desktopWindow);
                // This IDispatch belongs to Explorer, so ShellExecute uses its
                // ordinary desktop token even when UAC used another admin account.
                ((dynamic)shell).ShellExecute(target,"","","open",1);
                return "Команда запуска ChatGPT отправлена Windows.";
            } finally {for(int i=com.Count-1;i>=0;i--)Release(com[i]);}
        }
        static object Keep(List<object> objects,object value){if(value!=null)objects.Add(value);return value;}
        static void Release(object value){if(value!=null&&Marshal.IsComObject(value))try{Marshal.ReleaseComObject(value);}catch(InvalidComObjectException){}}
        static void CheckUnelevated(IntPtr window) {
            uint pid;GetWindowThreadProcessId(window,out pid);
            if(pid==0)throw new InvalidOperationException("Рабочий стол Windows недоступен.");
            IntPtr process=OpenProcess(0x1000,false,pid);if(process==IntPtr.Zero)throw new Win32Exception();
            IntPtr token=IntPtr.Zero;
            try {
                if(!OpenProcessToken(process,8,out token))throw new Win32Exception();
                int elevated,size;if(!GetTokenInformation(token,20,out elevated,4,out size))throw new Win32Exception();
                if(elevated!=0)throw new InvalidOperationException("Проводник запущен с повышенными правами. Автозапуск ChatGPT отменён: откройте его с обычными правами.");
            } finally {if(token!=IntPtr.Zero)CloseHandle(token);CloseHandle(process);}
        }
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
        [DllImport("advapi32.dll",SetLastError=true)] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
        [DllImport("advapi32.dll",SetLastError=true)] static extern bool GetTokenInformation(IntPtr token,int kind,out int value,int length,out int returned);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        [ComImport,Guid("6D5140C1-7436-11CE-8034-00AA006009FA"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellServiceProvider {void QueryService(ref Guid service,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out object result);}
        // Unused methods retain SDK vtable positions, including IOleWindow slots.
        [ComImport,Guid("000214E2-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellBrowser {
            void GetWindow(out IntPtr window);void ContextSensitiveHelp();void InsertMenusSB();void SetMenuSB();void RemoveMenusSB();
            void SetStatusTextSB();void EnableModelessSB();void TranslateAcceleratorSB();void BrowseObject();void GetViewStateStream();
            void GetControlWindow();void SendControlMsg();void QueryActiveShellView(out IShellView view);
        }
        [ComImport,Guid("000214E3-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellView {
            void GetWindow();void ContextSensitiveHelp();void TranslateAccelerator();void EnableModeless();void UIActivate();void Refresh();
            void CreateViewWindow();void DestroyViewWindow();void GetCurrentInfo();void AddPropertySheetPages();void SaveViewState();void SelectItem();
            void GetItemObject(uint kind,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out object result);
        }
    }
}
