using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Portfolio;

public sealed record ChatResult(bool Sharing=false,bool Connected=false,string? Model=null,string? Label=null,string? Error=null);
public static class ChatGptMarket
{
    public static async Task<ChatResult> Run(string action,string module,string storage,CancellationToken cancel,string input="")
    {
        string node=Path.Combine(module,OperatingSystem.IsWindows()?"node.exe":"node"),script=Path.Combine(module,"bridge.cjs");
        if(!File.Exists(node) || !File.Exists(script))throw new DataException("fcCloudMissing");
        var start=new ProcessStartInfo(node){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=module,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8};
        start.Environment.Remove("NODE_OPTIONS");start.Environment.Remove("NODE_EXTRA_CA_CERTS");
        start.Environment["NODE_USE_SYSTEM_CA"]="1";
        start.ArgumentList.Add(script);
        cancel.ThrowIfCancellationRequested();
        using var process=Process.Start(start)??throw new DataException("fcCloudError");
        var output=process.StandardOutput.ReadToEndAsync();
        var errors=process.StandardError.ReadToEndAsync();
        var exited=process.WaitForExitAsync();
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromMinutes(action=="connect"?11:4));
        try
        {
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new{action,directory=storage,input,rules=ForecastPrompt.Rules}));
            await process.StandardInput.FlushAsync();
            await exited.WaitAsync(limit.Token);
        }
        catch(OperationCanceledException)
        {
            process.StandardInput.Close();
            try{await exited.WaitAsync(TimeSpan.FromSeconds(4));}
            catch(TimeoutException){if(!process.HasExited)process.Kill(true);await exited;}
            cancel.ThrowIfCancellationRequested();throw new DataException("outlookTimeout");
        }
        await Task.WhenAll(output,errors);
        if(process.ExitCode!=0)throw new DataException("fcCloudError");
        var reply=JsonSerializer.Deserialize<ChatResult>(await output,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})
            ??throw new DataException("fcCloudError");
        if(reply.Error!=null)throw new DataException(reply.Error switch{
            "sign_in_required" or "reauth_required" or "invalid_grant"=>"fcSignIn",
            "sharing_not_enabled" or "subscription_sharing_user_not_eligible"=>"fcEligibility",
            "subscription_sharing_usage_limit_exceeded"=>"fcLimit",
            "invalid_direction"=>"fcInvalid","access_denied" or "cancelled"=>"outlookCancelled",
            "revocation_failed"=>"fcRevoke",
            "no_models"=>"fcNoModels",_=>"fcCloudError"});
        return reply;
    }
}

