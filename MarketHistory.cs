using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Xml;

internal enum MarketHistoryStatus {Ready,Unsupported,Unavailable}
internal struct MarketHistoryPoint {
    public readonly DateTime Date;
    public readonly decimal Rate,Open,High,Low;
    internal MarketHistoryPoint(DateTime date,decimal rate):this(date,rate,0,0,0){}
    internal MarketHistoryPoint(DateTime date,decimal rate,decimal open,decimal high,decimal low){
        Date=date;Rate=rate;Open=open;High=high;Low=low;
    }
}
internal sealed class MarketHistoryResult {
    public readonly string Base,Quote,Source,SourceUrl;
    public readonly MarketHistoryStatus Status;
    public readonly MarketHistoryPoint[] Points;
    public readonly bool HasCandles;
    internal MarketHistoryResult(string code,string quote,bool crypto,MarketHistoryStatus status,MarketHistoryPoint[] points){
        Base=code;Quote=quote;Source=crypto?MarketBook.CryptoSource:MarketBook.FiatSource;
        SourceUrl=crypto?"https://docs.kraken.com/api-reference/market-data/get-ohlc-data":"https://cbr.ru/development/sxml/";
        Status=status;Points=points??new MarketHistoryPoint[0];HasCandles=crypto&&status==MarketHistoryStatus.Ready;
    }
}

internal static class MarketHistory {
    const string BankBase="https://www.cbr.ru/scripts/";
    const string KrakenBase="https://api.kraken.com/0/public/OHLC?interval=1440&pair=";
    const int MaxBodyBytes=1024*1024;
    static readonly DateTime Unix=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    static readonly TimeSpan Moscow=TimeSpan.FromHours(3);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly HashSet<string> Fiat=new HashSet<string>(MarketBook.Fiat,StringComparer.Ordinal);
    static readonly Dictionary<string,string[]> KrakenPairs=new Dictionary<string,string[]>{
        {"BTC",new[]{"XBTUSD","XXBTZUSD","BTCUSD","BTC/USD"}},{"ETH",new[]{"ETHUSD","XETHZUSD","ETH/USD"}},
        {"TON",new[]{"TONUSD","TON/USD"}},{"SOL",new[]{"SOLUSD","SOL/USD"}},{"XRP",new[]{"XRPUSD","XXRPZUSD","XRP/USD"}},
        {"DOGE",new[]{"DOGEUSD","XDGUSD","XXDGZUSD","DOGE/USD"}},{"ADA",new[]{"ADAUSD","ADA/USD"}},
        {"USDT",new[]{"USDTUSD","USDTZUSD","USDT/USD"}}
    };
    sealed class CacheEntry {
        public readonly DateTimeOffset Expiry;
        public readonly MarketHistoryResult Result;
        public CacheEntry(DateTimeOffset expiry,MarketHistoryResult result){Expiry=expiry;Result=result;}
    }
    static readonly object CacheLock=new object();
    static readonly Dictionary<string,CacheEntry> Cache=new Dictionary<string,CacheEntry>();
    static Dictionary<string,string> bankCodes;
    static DateTimeOffset bankExpiry;
    static readonly HttpClient Http=CreateClient();
    static HttpClient CreateClient(){
        var handler=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false};
        var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(9),MaxResponseContentBufferSize=MaxBodyBytes};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Slot-Windows/1.0");
        return client;
    }
    static string Code(string value){return (value??"").Trim().ToUpperInvariant();}
    static async Task<byte[]> Download(string uri,CancellationToken cancel){
        using(var response=await Http.GetAsync(uri,HttpCompletionOption.ResponseContentRead,cancel).ConfigureAwait(false)){
            response.EnsureSuccessStatusCode();
            var bytes=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            return bytes;
        }
    }
    public static async Task<MarketHistoryResult> LoadAsync(string code,string quote,int days,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        code=Code(code);quote=Code(quote);
        bool crypto=MarketBook.IsCrypto(code);
        if(crypto)quote="USD";
        else if(!Fiat.Contains(quote)||code==quote)quote=code=="RUB"?"USD":"RUB";
        if((!crypto&&!Fiat.Contains(code))||(days!=7&&days!=30&&days!=90&&days!=365))
            return new MarketHistoryResult(code,quote,crypto,MarketHistoryStatus.Unsupported,null);
        var now=DateTimeOffset.UtcNow;
        // Kraken's open day isn't historical; CBR series include reference rates published for today's date.
        var end=crypto?now.UtcDateTime.Date.AddDays(-1):now.ToOffset(Moscow).Date;
        var start=end.AddDays(1-days);
        string key=code+"/"+quote+"/"+days+"/"+end.ToString("yyyyMMdd",Inv);
        lock(CacheLock){CacheEntry entry;if(Cache.TryGetValue(key,out entry)&&entry.Expiry>now)return entry.Result;}
        MarketHistoryResult result;
        try{
            result=crypto?await ReadKraken(code,start,end,cancel).ConfigureAwait(false):
                await ReadBank(code,quote,start,end,cancel).ConfigureAwait(false);
        }catch(OperationCanceledException){
            if(cancel.IsCancellationRequested)throw;
            result=new MarketHistoryResult(code,quote,crypto,MarketHistoryStatus.Unavailable,null);
        }catch(Exception e){
            if(!(e is HttpRequestException)&&!(e is XmlException)&&!(e is InvalidOperationException)&&
                !(e is IOException)&&!(e is ArgumentException)&&!(e is FormatException)&&!(e is OverflowException))throw;
            result=new MarketHistoryResult(code,quote,crypto,MarketHistoryStatus.Unavailable,null);
        }
        cancel.ThrowIfCancellationRequested();
        lock(CacheLock){
            // Short failure TTL for retry, bounded independently from the user's currencies.
            Cache[key]=new CacheEntry(DateTimeOffset.UtcNow.AddMinutes(result.Status==MarketHistoryStatus.Ready?(crypto?10:30):.15),result);
            while(Cache.Count>48)Cache.Remove(Cache.OrderBy(e=>e.Value.Expiry).First().Key);
        }
        return result;
    }
    static async Task<MarketHistoryResult> ReadKraken(string code,DateTime start,DateTime end,CancellationToken cancel){
        string[] pairs;
        if(!KrakenPairs.TryGetValue(code,out pairs))
            return new MarketHistoryResult(code,"USD",true,MarketHistoryStatus.Unsupported,null);
        var since=((long)(start-Unix).TotalSeconds-1).ToString(Inv);
        var bytes=await Download(KrakenBase+pairs[0]+"&since="+since,cancel).ConfigureAwait(false);
        return ParseKraken(Encoding.UTF8.GetString(bytes),code,pairs,start,end);
    }
    static MarketHistoryResult ParseKraken(string text,string code,string[] pairs,DateTime start,DateTime end){
        var json=new JavaScriptSerializer{MaxJsonLength=MaxBodyBytes,RecursionLimit=20}.DeserializeObject(text) as IDictionary<string,object>;
        object rawErrors,rawData;
        if(json==null||!json.TryGetValue("error",out rawErrors)||!(rawErrors is object[]))
            return new MarketHistoryResult(code,"USD",true,MarketHistoryStatus.Unavailable,null);
        var errors=(object[])rawErrors;
        if(errors.Length>0){
            bool unsupported=errors.OfType<string>().Any(e=>e.IndexOf("unknown asset pair",StringComparison.OrdinalIgnoreCase)>=0);
            return new MarketHistoryResult(code,"USD",true,unsupported?MarketHistoryStatus.Unsupported:MarketHistoryStatus.Unavailable,null);
        }
        if(!json.TryGetValue("result",out rawData)||!(rawData is IDictionary<string,object>))
            return new MarketHistoryResult(code,"USD",true,MarketHistoryStatus.Unavailable,null);
        var rows=((IDictionary<string,object>)rawData).Where(e=>pairs.Contains(e.Key,StringComparer.OrdinalIgnoreCase))
            .Select(e=>e.Value as object[]).FirstOrDefault();
        var points=new SortedDictionary<DateTime,MarketHistoryPoint>();
        if(rows!=null)for(int i=0;i<rows.Length-1;i++){
            var row=rows[i] as object[];
            // Kraken always includes an uncommitted last entry; exclude it even from a cached response.
            long seconds;decimal open,high,low,close;
            if(row==null||row.Length<5||!long.TryParse(Convert.ToString(row[0],Inv),NumberStyles.None,Inv,out seconds)||
                seconds<0||seconds>4102444800L||seconds%86400!=0||!Positive(row[1] as string,out open)||
                !Positive(row[2] as string,out high)||!Positive(row[3] as string,out low)||!Positive(row[4] as string,out close)||
                low>Math.Min(open,close)||high<Math.Max(open,close))continue;
            var date=Unix.AddSeconds(seconds).Date;
            if(date<start||date>end)continue;
            points[date]=new MarketHistoryPoint(date,close,open,high,low);
        }
        return new MarketHistoryResult(code,"USD",true,points.Count>0?MarketHistoryStatus.Ready:MarketHistoryStatus.Unavailable,points.Values.ToArray());
    }
    static async Task<MarketHistoryResult> ReadBank(string code,string quote,DateTime start,DateTime end,CancellationToken cancel){
        var ids=await BankCodes(cancel).ConfigureAwait(false);
        string baseId=null,quoteId=null;
        if((code!="RUB"&&!ids.TryGetValue(code,out baseId))||(quote!="RUB"&&!ids.TryGetValue(quote,out quoteId)))
            return new MarketHistoryResult(code,quote,false,MarketHistoryStatus.Unsupported,null);
        var a=ReadBankSeries(baseId,start,end,cancel);var b=ReadBankSeries(quoteId,start,end,cancel);
        await Task.WhenAll(a,b).ConfigureAwait(false);
        var points=Cross(a.Result,b.Result);
        return new MarketHistoryResult(code,quote,false,points.Length>0?MarketHistoryStatus.Ready:MarketHistoryStatus.Unavailable,points);
    }
    static async Task<Dictionary<string,string>> BankCodes(CancellationToken cancel){
        lock(CacheLock)if(bankCodes!=null&&bankExpiry>DateTimeOffset.UtcNow)return bankCodes;
        var fresh=ParseBankCodes(await Download(BankBase+"XML_valFull.asp",cancel).ConfigureAwait(false));
        if(!fresh.ContainsKey("USD")||!fresh.ContainsKey("EUR"))throw new FormatException("Unexpected currency catalog");
        lock(CacheLock){bankCodes=fresh;bankExpiry=DateTimeOffset.UtcNow.AddHours(12);}
        return fresh;
    }
    static Dictionary<string,string> ParseBankCodes(byte[] bytes){
        var root=ReadXml(bytes,"Valuta");
        var ids=new Dictionary<string,string>();
        foreach(XmlElement entry in root.SelectNodes("Item").OfType<XmlElement>()){
            string code=Val(entry,"ISO_Char_Code");string id=entry.GetAttribute("ID");
            if(code!="RUB"&&Fiat.Contains(code)&&id.Length>=6&&id.Length<=8&&id[0]=='R'&&id.All(c=>c>='0'&&c<='9'||c>='A'&&c<='Z'))ids[code]=id;
        }
        return ids;
    }
    static async Task<Dictionary<DateTime,decimal>> ReadBankSeries(string id,DateTime start,DateTime end,CancellationToken cancel){
        // RUB is a unit reference, not a series. Only other side's published dates are included.
        if(id==null)return null;
        var url=BankBase+"XML_dynamic.asp?date_req1="+start.ToString("dd'/'MM'/'yyyy",Inv)+"&date_req2="+end.ToString("dd'/'MM'/'yyyy",Inv)+"&VAL_NM_RQ="+id;
        return ParseBankSeries(await Download(url,cancel).ConfigureAwait(false),id,start,end);
    }
    static Dictionary<DateTime,decimal> ParseBankSeries(byte[] bytes,string id,DateTime start,DateTime end){
        var root=ReadXml(bytes,"ValCurs");
        if(root.GetAttribute("ID")!=id)throw new FormatException("Unexpected currency series");
        var rates=new Dictionary<DateTime,decimal>();
        foreach(XmlElement row in root.SelectNodes("Record").OfType<XmlElement>()){
            DateTime date;decimal amount,price;
            if(row.GetAttribute("Id")!=id||!DateTime.TryParseExact(row.GetAttribute("Date"),"dd.MM.yyyy",Inv,DateTimeStyles.None,out date)||
                date<start||date>end||!Positive(Val(row,"Nominal"),out amount)||!Positive(Val(row,"Value"),out price))continue;
            try{decimal perUnit=price/amount;if(perUnit>0)rates[date]=perUnit;}catch(OverflowException){}
        }
        return rates;
    }
    static MarketHistoryPoint[] Cross(Dictionary<DateTime,decimal> source,Dictionary<DateTime,decimal> target){
        var days=source==null?target:source;
        var points=new List<MarketHistoryPoint>();
        if(days!=null)foreach(var date in days.Keys.OrderBy(x=>x)){
            decimal a=1,b=1;
            if((source!=null&&!source.TryGetValue(date,out a))||(target!=null&&!target.TryGetValue(date,out b))||a<=0||b<=0)continue;
            try{decimal v=a/b;if(v>0)points.Add(new MarketHistoryPoint(date,v));}catch(OverflowException){}
        }
        return points.ToArray();
    }
    static XmlElement ReadXml(byte[] bytes,string element){
        var doc=new XmlDocument{XmlResolver=null};
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxBodyBytes};
        using(var stream=new MemoryStream(bytes,false))using(var reader=XmlReader.Create(stream,settings))doc.Load(reader);
        if(doc.DocumentElement==null||doc.DocumentElement.Name!=element)throw new FormatException("Unexpected XML response");
        return doc.DocumentElement;
    }
    static string Val(XmlElement row,string key){
        var node=row[key];return node==null?"":node.InnerText.Trim();
    }
    static bool Positive(string raw,out decimal value){
        return decimal.TryParse((raw??"").Replace(',','.'),NumberStyles.AllowDecimalPoint,Inv,out value)&&value>0;
    }
    internal static void SelfTest(){
        var jan=new DateTime(2026,1,1);
        var ids=ParseBankCodes(Encoding.UTF8.GetBytes("<Valuta><Item ID='R01235'><ISO_Char_Code>USD</ISO_Char_Code></Item><Item ID='R01090B'><ISO_Char_Code>BYN</ISO_Char_Code></Item></Valuta>"));
        var usd=ParseBankSeries(Encoding.UTF8.GetBytes("<ValCurs ID='R01235'><Record Date='01.01.2026' Id='R01235'><Nominal>1</Nominal><Value>80,50</Value></Record><Record Date='03.01.2026' Id='R01235'><Nominal>1</Nominal><Value>82</Value></Record></ValCurs>"),"R01235",jan,jan.AddDays(6));
        var kzt=new Dictionary<DateTime,decimal>{{jan,.161m},{jan.AddDays(1),.16m}};
        var cross=Cross(usd,kzt);var rub=Cross(null,usd);
        if(ids["BYN"]!="R01090B"||cross.Length!=1||cross[0].Date!=jan||cross[0].Rate!=500m||rub.Length!=2||rub[1].Rate!=1m/82)
            throw new InvalidOperationException("Historical fiat join or published-date conversion failed");
        var start=Unix.AddDays(20000);
        const string candles="{\"error\":[],\"result\":{\"XXBTZUSD\":[[1728000000,\"30\",\"35\",\"29\",\"34\"],[1728086400,\"34\",\"40\",\"33\",\"39\"]],\"last\":1728086400}}";
        var crypto=ParseKraken(candles,"BTC",KrakenPairs["BTC"],start,start);
        if(crypto.Status!=MarketHistoryStatus.Ready||!crypto.HasCandles||crypto.Points.Length!=1||crypto.Points[0].Rate!=34m||
            crypto.Points[0].High!=35m||ParseKraken("{\"error\":[\"EQuery:Unknown asset pair\"]}","BTC",KrakenPairs["BTC"],start,start).Status!=MarketHistoryStatus.Unsupported)
            throw new InvalidOperationException("Kraken daily candle or open interval guard failed");
        using(var canceled=new CancellationTokenSource()){
            canceled.Cancel();try{LoadAsync("USD","RUB",7,canceled.Token).GetAwaiter().GetResult();}
            catch(OperationCanceledException){return;}
        }
        throw new InvalidOperationException("Market history cancellation failed");
    }
}
