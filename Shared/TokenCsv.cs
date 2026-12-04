using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

namespace Portfolio;

public static class TokenCsv
{
    static readonly string[] Columns=["Timestamp (UTC)","Transaction Description","Currency","Amount","To Currency","To Amount","Native Currency","Native Amount","Native Amount (in USD)","Transaction Kind","Transaction Hash"];
    static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
    static TextFieldParser Open(string path)
    {
        var parser=new TextFieldParser(path,Encoding.UTF8,true){HasFieldsEnclosedInQuotes=true};
        parser.SetDelimiters(",");
        return parser;
    }

    public static bool Recognizes(string path)
    {
        using var parser=Open(path);
        var header=parser.ReadFields()??[];
        return header.Contains(Columns[0],StringComparer.OrdinalIgnoreCase) && header.Contains(Columns[9],StringComparer.OrdinalIgnoreCase);
    }

    static decimal Number(string value)=>decimal.Parse(value.Replace(',','.'),NumberStyles.Float,Invariant);

    public static WebJournal Import(string path,WebJournal book)
    {
        using var parser=Open(path);
        var header=parser.ReadFields()??[];
        var indices=Columns.Select(column=>Array.FindIndex(header,s=>s.Equals(column,StringComparison.OrdinalIgnoreCase))).ToArray();
        if(indices.Take(10).Contains(-1))throw new DataException("csvError");
        var entries=book.Entries.ToDictionary(e=>e.Key);
        var copies=new Dictionary<string,int>();
        while(!parser.EndOfData)
        {
            long line=parser.LineNumber;
            try
            {
                var fields=parser.ReadFields();
                if(fields==null || fields.Length!=header.Length)throw new FormatException();
                var cells=indices.Select(i=>i<0?"":fields[i].Trim()).ToArray();
                var at=DateTimeOffset.ParseExact(cells[0],"yyyy-MM-dd HH:mm:ss",Invariant,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal);
                string kind=cells[9],asset=cells[2],to=cells[4],native=cells[6];
                decimal amount=Number(cells[3]);
                decimal? destination=cells[5]==""?null:Number(cells[5]);
                decimal? value=cells[7]==""?null:Math.Abs(Number(cells[7]));
                string valuation=value!=null && WebTradeParser.IsFiat(native)?native:"";
                WebDeal? Make(string side,string coin,decimal quantity,string quote,decimal cash)=>
                    quantity>0 && WebTradeParser.IsAsset(coin)?new(at,true,side,coin,quote,quantity,cash):null;
                var deal=kind switch
                {
                    "viban_purchase" when amount<0 && destination>0 && WebTradeParser.IsFiat(asset)=>Make("BUY",to,destination.Value,asset,-amount),
                    "crypto_purchase" when amount>0 && valuation!="" && value>0=>Make("BUY",asset,amount,native,value.Value),
                    "crypto_viban_exchange" when amount<0 && destination>0 && WebTradeParser.IsFiat(to)=>Make("SELL",asset,-amount,to,destination.Value),
                    "finance.dpos.compound_interest.crypto_wallet" or "finance.dpos.non_compound_interest.crypto_wallet" or
                    "rewards_platform_deposit_credited" or "finance.airdrop_arena.reward.crypto_wallet" or
                    "crypto_earn_interest_paid" or "supercharger_reward_to_app_credited" when amount>0=>Make("REWARD",asset,amount,valuation,value??0),
                    "dust_conversion_debited" when amount<0 && asset!="CRO"=>Make("SWAP_OUT",asset,-amount,valuation,value??0),
                    "crypto_wallet_swap_debited" when amount<0=>Make("SWAP_OUT",asset,-amount,valuation,value??0),
                    "crypto_wallet_swap_credited" when amount>0=>Make("SWAP_IN",asset,amount,valuation,value??0),
                    "dust_conversion_credited" when amount>0 && asset=="CRO"=>Make("SWAP_IN",asset,amount,valuation,value??0),
                    "finance.dpos.staking.crypto_wallet" or "finance.airdrop_arena.deposit.crypto_wallet" or
                    "crypto_earn_program_created" or "supercharger_deposit" when amount<0=>Make("LOCK",asset,-amount,valuation,value??0),
                    "finance.dpos.unstaking.crypto_wallet" or "finance.airdrop_arena.withdrawal.crypto_wallet" or
                    "crypto_earn_program_withdrawn" or "supercharger_withdrawal" when amount>0=>Make("UNLOCK",asset,amount,valuation,value??0),
                    "admin_wallet_credited" when amount>0=>Make("ADJUST",asset,amount,valuation,value??0),
                    _=>null
                };
                // Native estimates and translated descriptions can differ between two exports.
                string[] parts=[cells[0],kind,asset,amount.ToString("G29",Invariant),to,destination?.ToString("G29",Invariant)??"",cells[10]];
                string id=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(parts)));
                int ordinal=copies.GetValueOrDefault(id)+1;
                copies[id]=ordinal;
                string key=id+"-"+ordinal.ToString(Invariant);
                entries.TryAdd(key,new(key,cells[10],deal,[new(Columns,cells,"en",native)],deal?.Signature??"",Observed:new(at,true)));
            }
            catch(Exception e) when(e is FormatException or OverflowException or MalformedLineException)
            {throw new FormatException(line.ToString(Invariant),e);}
        }
        if(copies.Count==0)throw new DataException("tokenEmpty");
        return TerraAirdrop.Recognize(book with{Entries=entries.Values.ToList(),TokenSource=true});
    }
}
