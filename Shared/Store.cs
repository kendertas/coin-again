using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;
namespace Portfolio;

public sealed class Store(string directory)
{
    private string PathName => Path.Combine(directory,"account.bin");
    string Backup=>PathName+".bak";
    public bool Recovered {get;private set;}
    public int ImportTokenCsv(Profile profile,string path,FxRates? rates)
    {
        var old=profile.TokenJournal;
        var next=TokenCsv.Import(path,old);
        next=profile.Fx.CaptureBook(next,profile.Language,rates,old.Entries.Select(e=>e.Key).ToHashSet());
        var saved=profile.Copy();
        saved.TokenJournal=next;saved.ShowTokenCsv=true;saved.WebEnabled=true;
        int added=next.Entries.Count-old.Entries.Count;
        saved.Log=[..profile.Log];saved.Record(LogEntry.Now("Token CSV","tokenImported",added.ToString(),next.Entries.Count.ToString()));
        Save(saved);
        profile.TokenJournal=next;profile.ShowTokenCsv=true;profile.WebEnabled=true;profile.Log=saved.Log;
        return added;
    }
    public Profile Load()
    {
        Recovered=false;
        if(File.Exists(PathName) || File.Exists(Backup)){
            RemoveLegacyKeys(PathName);RemoveLegacyKeys(Backup);
        }
        try{return ReadProfile(PathName);}
        catch(FileNotFoundException) when(!File.Exists(Backup)){return new();}
        catch(DirectoryNotFoundException){return new();}
        catch(Exception ex) when((ex is FileNotFoundException or CryptographicException or JsonException or InvalidDataException) && File.Exists(Backup))
        {
            var profile=ReadProfile(Backup);Recovered=true;return profile;
        }
    }
    // Rewrite each legacy copy independently, preserving its own ledger and recovery point.
    static void RemoveLegacyKeys(string path)
    {
        if(!File.Exists(path))return;
        byte[] plain;
        try{plain=ArchiveProtection.Unprotect(File.ReadAllBytes(path));}
        catch(CryptographicException){return;} // Load can recover through the other copy.
        try{
            using var doc=JsonDocument.Parse(plain);
            if(doc.RootElement.ValueKind!=JsonValueKind.Object)return;
            if(!doc.RootElement.TryGetProperty("Keys",out _) && !doc.RootElement.TryGetProperty("DetachedExchangeId",out _))return;
            var data=JsonNode.Parse(plain)!.AsObject();
            if(data["Keys"]!=null)data["WebEnabled"]=true;
            data.Remove("Keys");data.Remove("DetachedExchangeId");
            var clean=JsonSerializer.SerializeToUtf8Bytes(data);
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    stream.Write(ArchiveProtection.Protect(clean));stream.Flush(true);
                }
                File.Replace(temp,path,null);
            }finally{CryptographicOperations.ZeroMemory(clean);if(File.Exists(temp))File.Delete(temp);}
        }catch(JsonException){}finally{CryptographicOperations.ZeroMemory(plain);}
    }
    public void SaveForecasts(Profile profile,List<Forecast> forecasts)
    {
        var saved=profile.Copy();saved.Forecasts=forecasts;Save(saved);
        profile.Forecasts=forecasts;
    }
    static Profile ReadProfile(string path)
    {
        var plain=ArchiveProtection.Unprotect(File.ReadAllBytes(path));
        try
        {
            var profile=JsonSerializer.Deserialize<Profile>(plain) ?? throw new InvalidDataException();
            if(!profile.WebIndexed && profile.LastWebReading is {} saved)
            {
                profile.WebJournal=profile.WebJournal.Merge(saved,profile.Language);
                profile.WebIndexed=true;
            }
            profile.WebJournal=profile.WebJournal.RepairCardQuantities(profile.Language).RestoreRewardIncome(profile.Language);
            profile.TokenJournal=TerraAirdrop.Recognize(profile.TokenJournal);
            return profile;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    public void Save(Profile p,bool replaceRecovery=false)
    {
        Directory.CreateDirectory(directory);
        var plain=JsonSerializer.SerializeToUtf8Bytes(p);
        var tmp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";
        var backupTemp=tmp+".bak";
        try
        {
            var encrypted=ArchiveProtection.Protect(plain);
            using (var stream = new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            { stream.Write(encrypted); stream.Flush(true); }
            bool exists=File.Exists(PathName);
            if(replaceRecovery || !exists)
            {
                using(var stream=new FileStream(backupTemp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {stream.Write(encrypted);stream.Flush(true);}
                File.Move(backupTemp,Backup,true);
            }
            if(exists)File.Replace(tmp,PathName,replaceRecovery || Recovered?null:Backup);
            else File.Move(tmp,PathName);
            Recovered=false;
        }
        finally { CryptographicOperations.ZeroMemory(plain); if (File.Exists(tmp)) File.Delete(tmp);if(File.Exists(backupTemp))File.Delete(backupTemp); }
    }

    public void ResetWebHistory(Profile profile)
    {
        var oldBook=profile.WebJournal;var oldReading=profile.LastWebReading;var indexed=profile.WebIndexed;
        profile.WebJournal=oldBook with{Entries=[]};
        if(oldReading!=null && (oldReading.History!=false || WebJournal.LooksLikeHistory(oldReading)))profile.LastWebReading=null;
        profile.WebIndexed=true;
        try{Save(profile,true);}
        catch{profile.WebJournal=oldBook;profile.LastWebReading=oldReading;profile.WebIndexed=indexed;throw;}
    }

    public void ApplyFx(Profile profile,WebFx fx,FxRates? rates)
    {
        var old=profile.Fx;var book=profile.WebJournal;var token=profile.TokenJournal;var wallet=profile.Wallet;
        try
        {
            profile.Fx=fx;
            profile.WebJournal=fx.CaptureBook(book,profile.Language,rates);
            profile.TokenJournal=fx.CaptureBook(token,profile.Language,rates);
            if(wallet!=null)profile.Wallet=fx.CaptureWallet(wallet,rates,false);
            Save(profile);
        }
        catch{profile.Fx=old;profile.WebJournal=book;profile.TokenJournal=token;profile.Wallet=wallet;throw;}
    }

    public void SaveWallet(Profile profile,WebWallet wallet,FxRates? rates=null)
    {
        var previous=profile.Wallet;
        profile.Wallet=profile.Fx.CaptureWallet(wallet,rates,true);
        try{Save(profile);}catch{profile.Wallet=previous;throw;}
    }

    public int SaveWebReading(Profile profile,WebReading reading,FxRates? rates=null)
    {
        var oldBook=profile.WebJournal;var oldReading=profile.LastWebReading;
        var oldIndexed=profile.WebIndexed;var oldEnabled=profile.WebEnabled;var oldLog=profile.Log;
        var merged=oldBook.Merge(reading,profile.Language);
        var next=profile.Fx.CaptureBook(merged,profile.Language,rates,oldBook.Entries.Select(e=>e.Key).ToHashSet());
        int added=next.Entries.Count-oldBook.Entries.Count;
        profile.WebJournal=next;profile.LastWebReading=reading;profile.WebIndexed=true;profile.WebEnabled=true;
        profile.Log=[..oldLog];
        profile.Record(LogEntry.Now("Crypto.com Web","waSaved",added.ToString(),next.Entries.Count.ToString()));
        try{Save(profile);}
        catch
        {
            profile.WebJournal=oldBook;profile.LastWebReading=oldReading;profile.WebIndexed=oldIndexed;
            profile.WebEnabled=oldEnabled;profile.Log=oldLog;throw;
        }
        return added;
    }
}

