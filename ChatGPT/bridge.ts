import { createChatGPT, ChatGPTError } from "./sdk/packages/local/src/index";
import { createInterface } from "node:readline";
import { spawnSync } from "node:child_process";
import { createHmac, randomBytes, createCipheriv, createDecipheriv } from "node:crypto";
import { join } from "node:path";

// All credential bytes travel through private, redirected pipes.
function crypt(mode: "Protect"|"Unprotect", bytes: Uint8Array): Buffer {
    if(process.platform==="linux"){
        const secret=spawnSync("/usr/bin/secret-tool",["lookup","application","coin-again","purpose","wallet-v1"],{encoding:"utf8"});
        const master=Buffer.from(secret.stdout?.trim()??"", "base64");
        if(secret.status!==0 || master.length!==32)throw new ChatGPTError("storage_unavailable","Desktop keyring unavailable.");
        const key=createHmac("sha256",master).update("Coin Again / ChatGPT credentials / v1").digest();
        master.fill(0);
        try{
            if(mode==="Protect"){
                const nonce=randomBytes(12);
                const cipher=createCipheriv("aes-256-gcm",key,nonce);
                const ciphertext=Buffer.concat([cipher.update(bytes),cipher.final()]);
                return Buffer.concat([nonce,cipher.getAuthTag(),ciphertext]);
            }
            const decipher=createDecipheriv("aes-256-gcm",key,bytes.subarray(0,12));
            decipher.setAuthTag(bytes.subarray(12,28));
            return Buffer.concat([decipher.update(bytes.subarray(28)),decipher.final()]);
        }finally{key.fill(0);}
    }
    const command = "$ErrorActionPreference='Stop'; Add-Type -AssemblyName System.Security; " +
        "$b=[Convert]::FromBase64String([Console]::In.ReadToEnd()); " +
        "$r=[Security.Cryptography.ProtectedData]::" + mode +
        "($b,$null,[Security.Cryptography.DataProtectionScope]::CurrentUser); " +
        "[Console]::Out.Write([Convert]::ToBase64String($r))";
    const exe=join(process.env.SystemRoot!, "System32","WindowsPowerShell","v1.0","powershell.exe");
    const result=spawnSync(exe,["-NoProfile","-NonInteractive","-Command",command],
        {input:Buffer.from(bytes).toString("base64"),encoding:"utf8",windowsHide:true,maxBuffer:4*1024*1024});
    if(result.status!==0) throw new ChatGPTError("storage_unavailable","Windows credential protection failed.");
    return Buffer.from(result.stdout,"base64");
}

async function main(){
    const lines=createInterface({input:process.stdin,terminal:false});
    const input=lines[Symbol.asyncIterator]();
    const first=await input.next();
    if(first.done)throw new Error();
    const msg=JSON.parse(first.value);
    const cancel=new AbortController();
    void input.next().then(()=>cancel.abort());
    try {
        const client=createChatGPT({appName:"Coin Again",appId:"coin-again",redirectPort:0,
            sendHostId:true,storageDir:msg.directory,credentialEncryption:{id:process.platform==="linux"?"linux-keyring-v1":"windows-dpapi-v1",
                isAvailable:()=>process.platform==="win32" || process.platform==="linux",encrypt:s=>crypt("Protect",Buffer.from(s)),
                decrypt:b=>crypt("Unprotect",b).toString("utf8")}});
        if(msg.action==="disconnect"){await client.disconnect();return {sharing:false};}
        let session=await client.getSession();
        if(msg.action==="connect"){
            const pending=(await client.listProfiles()).find(p=>p.pending);
            session=await client.signIn({profileId:session.profileId??pending?.id,reconsent:true,signal:cancel.signal});
        }
        if(msg.action==="status" || msg.action==="connect")return {sharing:session.sharing,connected:session.status==="connected"};
        if(msg.action!=="forecast")throw new Error();
        if(!session.sharing)throw new ChatGPTError(session.status==="connected"?"sharing_not_enabled":"sign_in_required","Sign in to continue.");
        const models=await client.listModels({signal:cancel.signal});
        if(!models.length)throw new ChatGPTError("no_models","No available models.");
        const model=models[0].slug;
        const result=await client.streamResponse({model,instructions:msg.rules,input:msg.input,signal:cancel.signal});
        const label=result.text.trim().toUpperCase();
        if(!["UP","DOWN","MIXED"].includes(label))throw new ChatGPTError("invalid_direction","Invalid direction.");
        return {model,label,sharing:true};
    } finally {lines.close();process.stdin.pause();}
}
main().then(result=>process.stdout.write(JSON.stringify(result)),e=>
    process.stdout.write(JSON.stringify({error:e instanceof ChatGPTError?e.code:"bridge_error"})));

