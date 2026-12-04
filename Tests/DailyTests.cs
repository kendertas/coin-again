using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Portfolio;
partial class Tests
{
    static async Task DailyTests(string path,string[] args)
    {
        var dir=Path.Combine(path,"daily");Directory.CreateDirectory(dir);
        var db=new Store(dir);
        var local=new DateTime(2026,12,4,10,15,0,DateTimeKind.Local);
        var p=new Profile{Language="en",DailyHour=9,WebEnabled=true,
            DailyMethod=new("Local","balanced","focus"),
            Wallet=new(123,"wallet","EUR",55,[new("BTC",1,35),new("ETH",2,20),new("CRO",0,0),new("EUR",3,3)])};
        var day=DateOnly.FromDateTime(local);
        Check(DailyForecasts.Jobs(p,day).Select(j=>(j.Asset,j.Horizon)).SequenceEqual(new[]{("BTC",1),("BTC",7),("ETH",1),("ETH",7)}),"two horizons for each positive crypto holding; no fiat or zero balance");
        var calls=new List<(string,int)>();bool fail=true;
        Task<Forecast> Generate(string asset,string quote,int horizon,ForecastMethod method,CancellationToken cancel)
        {
            calls.Add((asset,horizon));
            if(asset=="BTC" && horizon==7 && fail)throw new DataException("outlookQuote");
            var now=new DateTimeOffset(local).ToUnixTimeMilliseconds();
            var m=new MarketOutlook(asset+"_"+quote,horizon,new(2,now),now,1,1,1,-1,0,1,5,8,1);
            return Task.FromResult(Forecast.Issue(m,now,method.Provider,"fixture",method.Recipe,method.Instruction,"MIXED"));
        }
        Task<int> Run()=>DailyForecasts.Run(p,db,local,Generate,default,()=>local);
        await Run();p.DailyEnabled=true;local=local.AddHours(-2);await Run();
        Check(calls.Count==0,"disabled or before local scheduled hour makes no calls");
        local=local.AddHours(2);
        Check(await Run()==1 && p.Forecasts.Count==3 && p.Log.Last().Values[0]=="BTC","single pair failure logged while other due assets complete");
        p=db.Load();await Run();Check(calls.Count==4,"restart during retry cooldown makes no additional calls");
        local=local.AddHours(1);fail=false;await Run();p=db.Load();await Run();
        Check(calls.Count==5 && p.Forecasts.Count==4 && p.Forecasts.All(f=>f.AutomaticDay==day),"restart retries only missing horizon and daily completions are idempotent");
        local=local.AddDays(3);await Run();
        Check(p.Forecasts.Count==8 && p.Forecasts.Select(f=>f.AutomaticDay).Distinct().Count()==2,"missed days never generate retroactive forecasts");
        p.ShowTokenCsv=true;
        Check(DailyForecasts.Jobs(p,day.AddDays(5)).Count==0,"active CSV excludes unrelated Web wallet holdings");
        var primary=Path.Combine(dir,"account.bin");
        foreach(var file in new[]{primary,primary+".bak"}){
            var old=JsonNode.Parse(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser))!;
            old["Keys"]=new JsonObject{["Key"]="old-test-key",["Secret"]="old-test-secret"};old["DetachedExchangeId"]="old-id";
            File.WriteAllBytes(file,ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(old),null,DataProtectionScope.CurrentUser));
        }
        Check(db.Load().Forecasts.Count==8 && new[]{primary,primary+".bak"}.All(file=>!Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser)).Contains("old-test")),"migration removes retired credentials from both encrypted copies and preserves forecasts");
        if(args.Contains("--verify-task")){
            var name="CoinAgain-Test-"+Guid.NewGuid().ToString("N");var cmd=Path.Combine(dir,"scheduler test.cmd");
            var marker=Path.Combine(dir,"scheduled.txt");
            File.WriteAllText(cmd,"@echo off\r\necho %1> \"%~dp0scheduled.txt\"\r\n");
            try{
                DailyTask.Configure(name,cmd,20,true);
                dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
                service.Connect();dynamic task=service.GetFolder(@"\").GetTask(name);
                Check((string)task.Definition.Actions.Item(1).Path==cmd && (bool)task.Definition.Settings.StartWhenAvailable,"Windows scheduler registered the exact executable path and missed-start recovery");
                task.Run(null);
                for(int n=0;n<100 && !File.Exists(marker);n++)await Task.Delay(150);
                Check(File.ReadAllText(marker).Trim()=="--daily-forecasts","Windows launches a hidden-job entry point with the expected argument");
            }finally{DailyTask.Configure(name,cmd,20,false);}
        }
    }
}
