using System.Globalization;
using System.IO;
using Microsoft.VisualBasic.FileIO;
namespace Portfolio;
public static class Csv
{
    public const string Header="trade_id,create_time_ns,instrument_name,side,traded_quantity,traded_price,fees,fee_instrument_name";
    public static List<Fill> Read(string path)
    {
        using var r=new TextFieldParser(path){TextFieldType=FieldType.Delimited,HasFieldsEnclosedInQuotes=true};
        r.SetDelimiters(",");
        var header=r.ReadFields()??throw new DataException("csvError");
        var keys=Header.Split(',').Select(k=>Array.IndexOf(header,k)).ToArray();
        if(keys.Any(i=>i<0)) throw new DataException("csvError");
        var rows=new List<Fill>();
        while(!r.EndOfData)
        {
            var row=r.ReadFields()??throw new DataException("csvError");
            if(keys.Max()>=row.Length) throw new DataException("csvError");
            string S(int i)=>row[keys[i]].Trim();
            decimal N(int i)=>decimal.Parse(S(i),NumberStyles.Float,CultureInfo.InvariantCulture);
            rows.Add(new(S(0),long.Parse(S(1),CultureInfo.InvariantCulture),S(2),S(3).ToUpperInvariant(),N(4),N(5),N(6),S(7)));
        }
        return Ledger.Merge([],rows);
    }
}

