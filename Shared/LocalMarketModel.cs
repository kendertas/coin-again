using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace Portfolio;

public static class LocalMarketModel
{
    public static async Task<string> Interpret(MarketOutlook data,string directory,CancellationToken cancel,string emphasis="Balance momentum against historical dispersion.")
    {
        string exe=Path.Combine(directory,OperatingSystem.IsWindows()?"llama-completion.exe":"llama-completion"),model=Path.Combine(directory,"model.gguf");
        if(!File.Exists(exe) || !File.Exists(model))throw new DataException("outlookNoModel");
        string prompt=$"""
            <|im_start|>system
            {ForecastPrompt.Rules}<|im_end|>
            <|im_start|>user
            {ForecastPrompt.Input(data,emphasis.Replace("<|","< |"))}<|im_end|>
            <|im_start|>assistant
            """;
        var start=new ProcessStartInfo(exe){WorkingDirectory=directory,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};
        foreach(string arg in new[]{"-m",model,"--offline","--no-display-prompt","--no-conversation","--no-warmup",
            "--threads","4","-c","2048","-n","8","--temp","0","--seed","42","--grammar","root ::= \"UP\" | \"DOWN\" | \"MIXED\"","-p",prompt+"\n"})
            start.ArgumentList.Add(arg);
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(90));cancel.ThrowIfCancellationRequested();
        using var process=Process.Start(start)??throw new DataException("outlookModelError");
        process.StandardInput.Close();
        var output=process.StandardOutput.ReadToEndAsync();
        var errors=process.StandardError.ReadToEndAsync();
        try{await process.WaitForExitAsync(limit.Token);}
        catch(OperationCanceledException)
        {
            if(!process.HasExited)process.Kill(entireProcessTree:true);
            await process.WaitForExitAsync();await Task.WhenAll(output,errors);
            cancel.ThrowIfCancellationRequested();
            throw new DataException("outlookTimeout");
        }
        await Task.WhenAll(output,errors);
        string label=(await output).Replace("[end of text]","").Trim();
        if(process.ExitCode!=0 || label is not ("UP" or "DOWN" or "MIXED"))throw new DataException("outlookModelError");
        return label;
    }
}
