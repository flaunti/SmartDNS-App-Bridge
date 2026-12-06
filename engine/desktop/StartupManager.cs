using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;

namespace SmartDNS {
    // requireAdministrator executables cannot reliably use the ordinary Windows Run key.
    // An interactive logon task grants the already-approved elevation without storing a password.
    static class StartupManager {
        const string Owner="SmartDNS App Bridge";
        static string UserSid {get {using(var identity=WindowsIdentity.GetCurrent())return identity.User.Value;}}
        static string TaskName {get {return "SmartDNS-App-Bridge-"+UserSid;}}
        static string Escape(string value) {return SecurityElement.Escape(value);}
        internal static string Definition(string executable,string sid) {
            string path=Path.GetFullPath(executable);
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>"+
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">"+
                "<RegistrationInfo><Author>"+Owner+"</Author><Description>Open SmartDNS App Bridge in the notification area at Windows sign-in.</Description></RegistrationInfo>"+
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>"+Escape(sid)+"</UserId><Delay>PT5S</Delay></LogonTrigger></Triggers>"+
                "<Principals><Principal id=\"User\"><UserId>"+Escape(sid)+"</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>"+
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"+
                "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>false</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable>"+
                "<Enabled>true</Enabled><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>"+
                "<Actions Context=\"User\"><Exec><Command>"+Escape(path)+"</Command><Arguments>--autostart</Arguments><WorkingDirectory>"+
                Escape(Path.GetDirectoryName(path))+"</WorkingDirectory></Exec></Actions></Task>";
        }
        static void Release(object value) {if(value!=null&&Marshal.IsComObject(value))Marshal.FinalReleaseComObject(value);}
        static bool Missing(COMException e) {return e.ErrorCode==unchecked((int)0x80070002);}
        internal static bool Matches(string xml,string executable) {
            var doc=new System.Xml.XmlDocument();doc.XmlResolver=null;doc.LoadXml(xml);
            var ns=new System.Xml.XmlNamespaceManager(doc.NameTable);ns.AddNamespace("t","http://schemas.microsoft.com/windows/2004/02/mit/task");
            var commands=doc.SelectNodes("/t:Task/t:Actions/t:Exec/t:Command",ns);
            var arguments=doc.SelectSingleNode("/t:Task/t:Actions/t:Exec/t:Arguments",ns);
            return commands.Count==1&&String.Equals(Path.GetFullPath(commands[0].InnerText.Trim('"')),Path.GetFullPath(executable),StringComparison.OrdinalIgnoreCase)
                &&arguments!=null&&arguments.InnerText=="--autostart";
        }
        public static bool IsEnabled(string executable) {return IsEnabled(executable,TaskName);}
        internal static bool IsEnabled(string executable,string taskName) {
            dynamic service=null,folder=null,task=null;
            try {
                service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));service.Connect();folder=service.GetFolder("\\");
                try {task=folder.GetTask(taskName);}catch(FileNotFoundException){return false;}catch(COMException e){if(Missing(e))return false;throw;}
                return (bool)task.Enabled&&Matches((string)task.Xml,executable);
            } finally {Release(task);Release(folder);Release(service);}
        }
        public static void SetEnabled(string executable,bool enabled) {SetEnabled(executable,enabled,TaskName);}
        internal static void SetEnabled(string executable,bool enabled,string taskName) {
            dynamic service=null,folder=null,task=null;
            try {
                service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));service.Connect();folder=service.GetFolder("\\");
                if(enabled) {
                    // TASK_CREATE_OR_UPDATE=6, TASK_LOGON_INTERACTIVE_TOKEN=3.
                    task=folder.RegisterTask(taskName,Definition(executable,UserSid),6,UserSid,null,3,null);
                    if(!(bool)task.Enabled||!Matches((string)task.Xml,executable))throw new InvalidOperationException("Windows не подтвердила настройку автозапуска.");
                } else {
                    try {task=folder.GetTask(taskName);}catch(FileNotFoundException){return;}catch(COMException e){if(Missing(e))return;throw;}
                    // Another portable copy may now own this user's startup entry.
                    if(Matches((string)task.Xml,executable))folder.DeleteTask(taskName,0);
                }
            } finally {Release(task);Release(folder);Release(service);}
        }
    }
}
