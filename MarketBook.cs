using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Xml;

// Indicative conversions, not quotes at which a trade or transfer can be executed.
sealed class MarketBook {
    public static readonly string[] Fiat={"USD","EUR","RUB","BYN","UAH","KZT","TRY","GBP","CHF","JPY","CNY","CAD","AUD","PLN","GEL","AMD","UZS","AED","INR","BRL","KRW","SEK","NOK","SGD","HKD"};
    public static readonly string[] Crypto={"BTC","ETH","TON","SOL","XRP","DOGE","ADA","USDT"};
    static readonly HashSet<string> fiatCodes=new HashSet<string>(Fiat,StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> cryptoCodes=new HashSet<string>(Crypto,StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string,string> KrakenNames=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
        {"XXBTZUSD","BTC"},{"XBTUSD","BTC"},{"BTCUSD","BTC"},{"XETHZUSD","ETH"},{"ETHUSD","ETH"},
        {"TONUSD","TON"},{"SOLUSD","SOL"},{"XXRPZUSD","XRP"},{"XRPUSD","XRP"},
        {"XDGUSD","DOGE"},{"XXDGZUSD","DOGE"},{"DOGEUSD","DOGE"},{"ADAUSD","ADA"},
        {"USDTZUSD","USDT"},{"USDTUSD","USDT"}
    };
    public const string FiatSource="Bank of Russia";
    public const string CryptoSource="Kraken";
    static readonly TimeSpan MoscowOffset=TimeSpan.FromHours(3);
    const string FiatUrl="https://www.cbr.ru/scripts/XML_daily.asp?date_req=";
    const string CryptoUrl="https://api.kraken.com/0/public/Ticker?pair=XBTUSD,ETHUSD,TONUSD,SOLUSD,XRPUSD,DOGEUSD,ADAUSD,USDTUSD";
    static readonly HttpClient http=MakeClient();

    sealed class Quotes {
        public readonly DateTimeOffset At;
        public readonly Dictionary<string,decimal> Dollars;
        public Quotes(DateTimeOffset at,Dictionary<string,decimal> dollars){At=at;Dollars=dollars;}
    }
    readonly object gate=new object();
    Quotes fiat,crypto;
    Task inFlight;
    DateTimeOffset nextFiat,nextCrypto;
    public DateTimeOffset? FiatAt { get {lock(gate){return fiat==null?(DateTimeOffset?)null:fiat.At;}} }
    public DateTimeOffset? CryptoAt { get {lock(gate){return crypto==null?(DateTimeOffset?)null:crypto.At;}} }

    static HttpClient MakeClient(){
        var client=new HttpClient{Timeout=TimeSpan.FromSeconds(9),MaxResponseContentBufferSize=1024*1024};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Slot-Windows/1.0");
        client.DefaultRequestHeaders.CacheControl=new CacheControlHeaderValue{NoCache=true};
        return client;
    }
    static string Code(string value){return (value??"").Trim().ToUpperInvariant();}
    public static bool IsCrypto(string value){return cryptoCodes.Contains(Code(value));}
    static bool Known(string code){return fiatCodes.Contains(code)||cryptoCodes.Contains(code);}
    static bool Rate(string code,Quotes fiat,Quotes crypto,out decimal price){
        if(code=="USD"){price=1;return true;}
        var table=IsCrypto(code)?crypto:fiat;
        price=0;
        return table!=null&&table.Dollars.TryGetValue(code,out price)&&price>0;
    }
    public bool TryConvert(decimal amount,string source,string target,out decimal result){
        result=0;
        source=Code(source);target=Code(target);
        if(amount<0||!Known(source)||!Known(target))return false;
        if(source==target){result=amount;return true;}
        decimal from,to;
        lock(gate){if(!Rate(source,fiat,crypto,out from)||!Rate(target,fiat,crypto,out to))return false;}
        try{
            result=amount*(from/to);
            if(amount>0&&result==0){result=0;return false;} // A sub-decimal result is not a genuine zero.
            return true;
        }catch(OverflowException){result=0;return false;}
    }
    public Task RefreshAsync(CancellationToken cancel){
        lock(gate){
            if(inFlight!=null&&!inFlight.IsCompleted)return inFlight;
            var now=DateTimeOffset.UtcNow;
            bool needFiat=now>=nextFiat,needCrypto=now>=nextCrypto;
            if(!needFiat&&!needCrypto)return Task.FromResult(0);
            inFlight=Task.WhenAll(needFiat?ReadFiat(now,cancel):Task.FromResult(0),needCrypto?ReadCrypto(cancel):Task.FromResult(0));
            return inFlight;
        }
    }
    async Task ReadFiat(DateTimeOffset now,CancellationToken cancel){
        Quotes fresh=null;
        try{
            var date=now.ToOffset(MoscowOffset).Date;
            byte[] bytes;
            using(var reply=await http.GetAsync(FiatUrl+date.ToString("dd'/'MM'/'yyyy",CultureInfo.InvariantCulture),cancel).ConfigureAwait(false)){
                reply.EnsureSuccessStatusCode();cancel.ThrowIfCancellationRequested();
                bytes=await reply.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            }
            using(var stream=new MemoryStream(bytes,false))fresh=ParseFiat(stream,date);
        }catch(HttpRequestException){}catch(TaskCanceledException){}catch(XmlException){}
        if(cancel.IsCancellationRequested)return;
        lock(gate){
            if(fresh!=null&&(fiat==null||fresh.At>=fiat.At))fiat=fresh;
            var checkedAt=DateTimeOffset.UtcNow;
            if(fresh==null)nextFiat=checkedAt.AddMinutes(2);
            else{
                var nextMidnight=new DateTimeOffset(checkedAt.ToOffset(MoscowOffset).Date.AddDays(1),MoscowOffset);
                var regular=checkedAt.AddMinutes(45);nextFiat=nextMidnight<regular?nextMidnight:regular;
            }
        }
    }
    async Task ReadCrypto(CancellationToken cancel){
        Quotes fresh=null;
        try{
            string json;
            using(var reply=await http.GetAsync(CryptoUrl,cancel).ConfigureAwait(false)){
                reply.EnsureSuccessStatusCode();cancel.ThrowIfCancellationRequested();
                json=await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
            fresh=ParseCrypto(json,DateTimeOffset.UtcNow);
        }catch(HttpRequestException){}catch(TaskCanceledException){}catch(ArgumentException){}catch(InvalidOperationException){}
        if(cancel.IsCancellationRequested)return;
        lock(gate){
            if(fresh!=null)crypto=fresh;
            nextCrypto=DateTimeOffset.UtcNow.AddSeconds(fresh==null?45:55);
        }
    }
    static string Value(XmlNode row,string child){
        var node=row.SelectSingleNode(child);return node==null?"":node.InnerText.Trim();
    }
    static Quotes ParseFiat(Stream stream,DateTime requested){
        var doc=new XmlDocument{XmlResolver=null};
        var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1<<20};
        using(var reader=XmlReader.Create(stream,settings))doc.Load(reader);
        var root=doc.DocumentElement;
        DateTime date;
        if(root==null||root.Name!="ValCurs"||
            !DateTime.TryParseExact(root.GetAttribute("Date"),"dd.MM.yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out date)||
            date>requested.Date)return null;
        var rubles=new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase){{"RUB",1}};
        foreach(XmlNode row in root.SelectNodes("Valute")){
            var code=Value(row,"CharCode");
            if(code=="RUB"||!fiatCodes.Contains(code))continue;
            decimal nominal,price;
            if(decimal.TryParse(Value(row,"Nominal"),NumberStyles.None,CultureInfo.InvariantCulture,out nominal)&&nominal>0&&
                decimal.TryParse(Value(row,"Value").Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out price)&&price>0){
                decimal effective=price/nominal;if(effective>0)rubles[code]=effective;
            }
        }
        decimal dollar;
        if(rubles.Count<3||!rubles.TryGetValue("USD",out dollar)||dollar<=0)return null;
        var dollars=new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase);
        foreach(var pair in rubles){
            try{decimal quote=pair.Value/dollar;if(quote>0)dollars[pair.Key]=quote;}catch(OverflowException){}
        }
        return new Quotes(new DateTimeOffset(date,MoscowOffset),dollars);
    }
    static Quotes ParseCrypto(string text,DateTimeOffset now){
        var parsed=new JavaScriptSerializer{MaxJsonLength=1<<20}.DeserializeObject(text) as IDictionary<string,object>;
        object errors,raw;
        if(parsed==null||!parsed.TryGetValue("error",out errors)||!(errors is object[])||((object[])errors).Length!=0||
           !parsed.TryGetValue("result",out raw))return null;
        var rows=raw as IDictionary<string,object>;
        if(rows==null)return null;
        var prices=new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase);
        foreach(var pair in rows){
            string code;object close;
            var row=pair.Value as IDictionary<string,object>;
            if(row==null||!KrakenNames.TryGetValue(pair.Key,out code)||!row.TryGetValue("c",out close))continue;
            var parts=close as object[];
            decimal price;
            if(parts!=null&&parts.Length>0&&decimal.TryParse(parts[0] as string,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out price)&&price>0)
                prices[code]=price;
        }
        return prices.Count==0?null:new Quotes(now,prices);
    }
    internal void LoadSelfTestQuotes(){
        var date=new DateTime(2026,1,3);
        const string fx="<ValCurs Date='02.01.2026'><Valute><CharCode>USD</CharCode><Nominal>1</Nominal><Value>80,00</Value></Valute><Valute><CharCode>EUR</CharCode><Nominal>1</Nominal><Value>100,00</Value></Valute><Valute><CharCode>KZT</CharCode><Nominal>100</Nominal><Value>20,00</Value></Valute></ValCurs>";
        using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(fx)))fiat=ParseFiat(stream,date);
        crypto=ParseCrypto("{\"error\":[],\"result\":{\"XXBTZUSD\":{\"c\":[\"50000.0\",\"1\"]},\"XETHZUSD\":{\"c\":[\"2500.0\",\"1\"]},\"TONUSD\":{\"c\":[\"5.0\",\"1\"]}}}",new DateTimeOffset(date,TimeSpan.Zero));
    }
    internal static void SelfTest(){
        var date=new DateTime(2026,1,3);
        var m=new MarketBook();m.LoadSelfTestQuotes();
        decimal value;
        if(m.FiatAt!=new DateTimeOffset(date.AddDays(-1),MoscowOffset)||m.CryptoAt!=new DateTimeOffset(date,TimeSpan.Zero)||
            !m.TryConvert(1,"USD","RUB",out value)||value!=80||
            !m.TryConvert(1," eur ","KZT",out value)||value!=500||
            !m.TryConvert(100,"RUB","TON",out value)||value!=.25m||
            !m.TryConvert(1,"BTC","ETH",out value)||value!=20||
            m.TryConvert(1,"USD","BYN",out value)||m.TryConvert(1,"USD","XXX",out value)||
            m.TryConvert(decimal.MaxValue,"BTC","USD",out value)||m.TryConvert(-1,"USD","EUR",out value)||
            ParseCrypto("{\"error\":[\"rate limited\"],\"result\":{}}",DateTimeOffset.UtcNow)!=null)
            throw new InvalidOperationException("Market conversion fixture failed.");
    }
}
