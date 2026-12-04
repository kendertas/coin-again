using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Portfolio;

public static class DailyTask
{
    public static string Name=>"CoinAgain-Daily-"+WindowsIdentity.GetCurrent().User!.Value;
    public static void Configure(string name,string executable,int hour,bool enabled)
    {
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true)!)!;
        service.Connect();
        dynamic folder=service.GetFolder(@"\");
        if(!enabled){
            try{folder.DeleteTask(name,0);}catch(COMException e) when(e.HResult==unchecked((int)0x80070002)){}
            return;
        }
        dynamic task=service.NewTask(0);
        string sid=WindowsIdentity.GetCurrent().User!.Value;
        task.Principal.UserId=sid;task.Principal.LogonType=3;task.Principal.RunLevel=0;
        task.Settings.StartWhenAvailable=true;
        task.Settings.DisallowStartIfOnBatteries=false;task.Settings.StopIfGoingOnBatteries=false;
        task.Settings.MultipleInstances=2;task.Settings.ExecutionTimeLimit="PT12H";
        task.Settings.RestartInterval="PT35M";task.Settings.RestartCount=2;
        dynamic trigger=task.Triggers.Create(2);
        trigger.StartBoundary=DateTime.Today.AddHours(hour).ToString("s",CultureInfo.InvariantCulture);
        trigger.DaysInterval=1;
        dynamic logon=task.Triggers.Create(9);
        logon.UserId=sid;logon.Delay="PT1M";
        dynamic action=task.Actions.Create(0);
        action.Path=executable;action.Arguments="--daily-forecasts";action.WorkingDirectory=Path.GetDirectoryName(executable);
        folder.RegisterTaskDefinition(name,task,6,sid,null,3);
    }
}
