using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    const string SlotWallCommons="https://commons.wikimedia.org/w/api.php";
    const string SlotWallProps="url|size|mime|sha1|extmetadata";
    const string SlotWallMeta="Artist|Attribution|LicenseShortName|LicenseUrl|Copyrighted|Restrictions|DeletionReason|NonFree";
    const int SlotWallPageSize=20,SlotWallMaxResults=120,SlotWallPagesPerAction=3,SlotWallThumbCap=900000,SlotWallImageCap=24*1024*1024;
    static readonly int[] SlotWallResolution={0,1080,1440,2160};
    sealed class SlotWallTopic {
        public readonly string Ru,En,Query;
        public SlotWallTopic(string ru,string en,string query){Ru=ru;En=en;Query=query;}
    }
    static readonly SlotWallTopic[] WallpaperTopics={
        new SlotWallTopic("Космос","Space","nebula Hubble"),
        new SlotWallTopic("Северное сияние","Aurora","aurora borealis"),
        new SlotWallTopic("Ночной город","City at night","city skyline night"),
        new SlotWallTopic("Горы","Mountains","mountain landscape"),
        new SlotWallTopic("Туманный лес","Misty forests","fog forest"),
        new SlotWallTopic("Океан","Ocean","ocean waves aerial"),
        new SlotWallTopic("Дюны","Dunes","desert sand dunes"),
        new SlotWallTopic("Абстракция","Abstract","abstract fractal")
    };
    static readonly HttpClient SlotWallHttp=MakeSlotWallClient();
    static readonly Dictionary<string,string> SlotWallRussian=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        {"космос","space"},{"горы","mountains"},{"гора","mountain"},{"лес","forest"},{"ночь","night"},{"город","city"},
        {"океан","ocean"},{"море","sea"},{"дождь","rain"},{"снег","snow"},{"закат","sunset"},{"рассвет","sunrise"},
        {"минимализм","minimalism"},{"пустыня","desert"},{"туман","mist"},{"звёзды","stars"},{"звезды","stars"},
        {"абстракция","abstract"},{"синий","blue"},{"тёмный","dark"},{"темный","dark"},{"зелёный","green"},{"черный","black"}
    };
    sealed class SlotWallItem {
        public string Key{get;set;} public string Title{get;set;} public string Artist{get;set;} public string License{get;set;}
        public string LicenseUrl{get;set;} public string Page{get;set;} public string Original{get;set;} public string Thumb{get;set;}
        public string Sha{get;set;} public string Color{get;set;} public int Width{get;set;} public int Height{get;set;}
        public int PageId{get;set;} public int Local{get;set;} public int Museum{get;set;} public string MuseumImage{get;set;}
        [ScriptIgnore] public BitmapSource Display;
    }
    sealed class SlotWallReply {
        public SlotWallQuery query{get;set;}
        public Dictionary<string,object> @continue{get;set;}
    }
    sealed class SlotWallQuery {public SlotWallPage[] pages{get;set;}}
    sealed class SlotWallPage {public int pageid{get;set;}public int index{get;set;}public string title{get;set;}public SlotWallInfo[] imageinfo{get;set;}}
    sealed class SlotWallInfo {
        public string url{get;set;} public string thumburl{get;set;} public string descriptionurl{get;set;}
        public string sha1{get;set;} public string mime{get;set;} public int width{get;set;} public int height{get;set;} public int size{get;set;}
        public Dictionary<string,SlotWallValue> extmetadata{get;set;}
    }
    sealed class SlotWallValue {public string value{get;set;}}
    sealed class SlotWallGridItem {public SlotWallItem Item; public Border Card;public Image Image;public TextBlock Alt;public bool Started;}
    static HttpClient MakeSlotWallClient(){
        var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate});
        client.Timeout=TimeSpan.FromSeconds(18);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SlotWallpaper/1.2 (+https://github.com/uvi0n/Slot)");
        return client;
    }
    static Uri SlotWallUri(string value,string host,string prefix){
        Uri uri;
        return Uri.TryCreate(value,UriKind.Absolute,out uri)&&uri.Scheme=="https"&&uri.IsDefaultPort&&String.IsNullOrEmpty(uri.UserInfo)&&
            String.Equals(uri.Host,host,StringComparison.OrdinalIgnoreCase)&&uri.AbsolutePath.StartsWith(prefix,StringComparison.Ordinal)?uri:null;
    }
    static string SlotWallText(string value,int max){
        if(String.IsNullOrWhiteSpace(value))return "";
        var text=WebUtility.HtmlDecode(Regex.Replace(value,"<[^>]{0,512}>"," "));
        return new String(Regex.Replace(text,@"\s+"," ").Where(c=>!Char.IsControl(c)&&Char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(max).ToArray()).Trim();
    }
    static string[] SlotWallTokens(string query){
        return Regex.Matches((query??"").Trim().ToLowerInvariant(),@"[\p{L}\p{Nd}]{1,28}").Cast<Match>().Take(7).Select(m=>m.Value).Distinct().ToArray();
    }
    static string SlotWallQueryText(string input){
        var tokens=SlotWallTokens(input);
        return String.Join(" ",tokens.Select(w=>{string translated;return SlotWallRussian.TryGetValue(w,out translated)?translated:w;}));
    }
    static string SlotWallField(SlotWallInfo i,string key){
        SlotWallValue value;
        return i.extmetadata!=null&&i.extmetadata.TryGetValue(key,out value)&&value!=null?value.value??"":"";
    }
    static bool SlotWallGoodSize(int width,int height){return width>=1&&height>=1&&width<=7680&&height<=7680&&(long)width*height<=32L*1024L*1024L;}
    static SlotWallItem ReadSlotWallPage(SlotWallPage page){
        if(page==null||page.pageid<=0||page.imageinfo==null||page.imageinfo.Length!=1)return null;
        var i=page.imageinfo[0];
        if(i==null||!SlotWallGoodSize(i.width,i.height)||i.width<700||i.height<450||i.size<1||i.size>SlotWallImageCap||
            (i.mime!="image/jpeg"&&i.mime!="image/png")||String.IsNullOrEmpty(i.sha1)||!Regex.IsMatch(i.sha1,@"\A[a-z0-9]{31}\z|\A[a-f0-9]{40}\z"))return null;
        var original=SlotWallUri(i.url,"upload.wikimedia.org","/wikipedia/commons/");
        var thumb=SlotWallUri(i.thumburl,"upload.wikimedia.org","/wikipedia/commons/thumb/");
        var article=SlotWallUri(i.descriptionurl,"commons.wikimedia.org","/wiki/File:");
        if(original==null||thumb==null||article==null||original.AbsolutePath.Contains("/thumb/")||!String.IsNullOrWhiteSpace(SlotWallField(i,"Restrictions"))||
            !String.IsNullOrWhiteSpace(SlotWallField(i,"DeletionReason"))||SlotWallField(i,"NonFree").Equals("true",StringComparison.OrdinalIgnoreCase))return null;
        string license=SlotWallText(SlotWallField(i,"LicenseShortName"),50),licenseUrl=SlotWallField(i,"LicenseUrl");
        string author=SlotWallText(SlotWallField(i,"Attribution"),140);
        if(author.Length==0)author=SlotWallText(SlotWallField(i,"Artist"),140);
        bool pd=license.Equals("Public domain",StringComparison.OrdinalIgnoreCase)&&SlotWallField(i,"Copyrighted").Equals("False",StringComparison.OrdinalIgnoreCase);
        var cc=SlotWallUri(licenseUrl,"creativecommons.org","/");
        bool cc0=cc!=null&&cc.AbsolutePath.StartsWith("/publicdomain/zero/1.0",StringComparison.Ordinal)&&license.StartsWith("CC0",StringComparison.OrdinalIgnoreCase);
        bool by=cc!=null&&Regex.IsMatch(cc.AbsolutePath,@"\A/licenses/by(?:-sa)?/(?:2\.0|2\.5|3\.0|4\.0)(?:/|\z)")&&
            Regex.IsMatch(license,@"\ACC BY(?:-SA)? (?:2\.0|2\.5|3\.0|4\.0)\z",RegexOptions.IgnoreCase)&&author.Length>0;
        if(!pd&&!cc0&&!by)return null;
        if(author.Length==0)author="Wikimedia Commons";
        string name=SlotWallText(page.title,160);
        if(name.StartsWith("File:",StringComparison.OrdinalIgnoreCase))name=name.Substring(5);
        name=Regex.Replace(name,@"\.(?:png|jpe?g)\z","",RegexOptions.IgnoreCase);
        return new SlotWallItem{Key="commons:"+page.pageid,Title=name,Artist=author,License=license,LicenseUrl=(cc!=null?cc:article).AbsoluteUri,
            Page=article.AbsoluteUri,Original=original.AbsoluteUri,Thumb=thumb.AbsoluteUri,PageId=page.pageid,Width=i.width,Height=i.height,Sha=i.sha1};
    }
    static async Task<byte[]> SlotWallDownload(Uri uri,int cap,CancellationToken cancel){
        if(uri==null)throw new IOException("Untrusted wallpaper source.");
        using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            deadline.CancelAfter(TimeSpan.FromSeconds(24));cancel=deadline.Token;
        using(var response=await SlotWallHttp.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false)){
            response.EnsureSuccessStatusCode();
            var length=response.Content.Headers.ContentLength;
            if(length.HasValue&&(length.Value<1||length.Value>cap))throw new IOException("Unexpected image size.");
            using(cancel.Register(response.Dispose))
            using(var src=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using(var dst=new MemoryStream()){
                var buffer=new byte[16384];
                for(;;){
                    int read=await src.ReadAsync(buffer,0,buffer.Length,cancel).ConfigureAwait(false);
                    if(read==0)break;
                    if(dst.Length+read>cap)throw new IOException("Wallpaper size limit.");
                    dst.Write(buffer,0,read);
                }
                return dst.ToArray();
            }
        }
    }
    }
    static async Task<SlotWallReply> SlotWallGet(string query,CancellationToken cancel){
        var uri=SlotWallUri(SlotWallCommons+"?action=query&format=json&formatversion=2&prop=imageinfo&iilimit=1&iiprop="+
            Uri.EscapeDataString(SlotWallProps)+"&iiextmetadatafilter="+Uri.EscapeDataString(SlotWallMeta)+"&iiurlwidth=640&"+query,
            "commons.wikimedia.org","/w/api.php");
        var data=await SlotWallDownload(uri,1024*1024,cancel).ConfigureAwait(false);
        return new JavaScriptSerializer{MaxJsonLength=1024*1024,RecursionLimit=20}.Deserialize<SlotWallReply>(Encoding.UTF8.GetString(data));
    }
    static string SlotWallSearchRequest(string query,int resolution,int offset){
        int minimum=SlotWallResolution[Math.Max(0,Math.Min(SlotWallResolution.Length-1,resolution))];
        var terms=query+" filew:>"+Math.Max(700,minimum).ToString(CultureInfo.InvariantCulture)+
            " fileh:>"+Math.Max(450,minimum).ToString(CultureInfo.InvariantCulture)+
            " filew:<7681 fileh:<7681 -filemime:svg -filemime:pdf -filemime:tiff -filemime:gif -filemime:webm";
        return "generator=search&gsrnamespace=6&gsrlimit="+SlotWallPageSize.ToString(CultureInfo.InvariantCulture)+
            "&gsrsearch="+Uri.EscapeDataString(terms)+"&gsroffset="+offset.ToString(CultureInfo.InvariantCulture);
    }
    static string SlotWallNext(SlotWallReply reply,int previous=0){
        object token;int offset;
        return reply!=null&&reply.@continue!=null&&reply.@continue.TryGetValue("gsroffset",out token)&&
            Int32.TryParse(Convert.ToString(token,CultureInfo.InvariantCulture),out offset)&&offset>previous&&offset<=800?offset.ToString(CultureInfo.InvariantCulture):null;
    }
    static BitmapSource DecodeSlotWall(byte[] data,int maximum,int? sourceWidth=null,int? sourceHeight=null){
        if(data==null||data.Length<8)return null;
        bool jpg=data[0]==255&&data[1]==216&&data[2]==255;
        bool png=data[0]==137&&data[1]==80&&data[2]==78&&data[3]==71&&data[4]==13&&data[5]==10&&data[6]==26&&data[7]==10;
        if(!jpg&&!png)return null;
        using(var input=new MemoryStream(data,false)){
            BitmapDecoder decoder=jpg?(BitmapDecoder)new JpegBitmapDecoder(input,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None):
                new PngBitmapDecoder(input,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
            if(decoder.Frames.Count!=1)return null;
            int w=decoder.Frames[0].PixelWidth,h=decoder.Frames[0].PixelHeight;
            if(!SlotWallGoodSize(w,h)||(sourceWidth.HasValue&&sourceWidth.Value!=w)||(sourceHeight.HasValue&&sourceHeight.Value!=h))return null;
            input.Position=0;var result=new BitmapImage();
            result.BeginInit();result.CacheOption=BitmapCacheOption.OnLoad;result.StreamSource=input;
            if(w>=h&&w>maximum)result.DecodePixelWidth=maximum;
            if(h>w&&h>maximum)result.DecodePixelHeight=maximum;
            result.EndInit();result.Freeze();return result;
        }
    }
    static Tuple<BitmapSource,string> DecodeSlotWallThumbnail(byte[] data,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        var thumbnail=DecodeSlotWall(data,640);
        if(thumbnail==null)return null;
        cancel.ThrowIfCancellationRequested();
        return Tuple.Create(thumbnail,SlotWallColor(thumbnail));
    }
    static string SlotWallSha(byte[] data,bool hex){
        byte[] bytes;using(var hash=SHA1.Create())bytes=hash.ComputeHash(data);
        if(hex)return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
        const string digits="0123456789abcdefghijklmnopqrstuvwxyz";
        var text=new char[31];
        for(int p=text.Length-1;p>=0;p--){
            int remainder=0;
            for(int j=0;j<bytes.Length;j++){
                int next=(remainder<<8)+bytes[j];bytes[j]=(byte)(next/36);remainder=next%36;
            }
            text[p]=digits[remainder];
        }
        return new String(text);
    }
    static string SlotWallColor(BitmapSource art){
        var sample=new TransformedBitmap(art,new ScaleTransform(10d/art.PixelWidth,10d/art.PixelHeight));
        var b=new FormatConvertedBitmap(sample,PixelFormats.Bgra32,null,0);
        int size=b.PixelWidth*b.PixelHeight;var data=new byte[size*4];b.CopyPixels(data,b.PixelWidth*4,0);
        double r=0,g=0,bl=0;
        for(int j=0;j<data.Length;j+=4){bl+=data[j];g+=data[j+1];r+=data[j+2];}
        if(size==0)return "";
        r/=size;g/=size;bl/=size;
        if(r*.21+g*.72+bl*.07<58)return "dark";
        if(r>g*1.12&&r>bl*1.12)return "warm";
        if(bl>r*1.08&&bl>g*1.03)return "cool";
        if(g>r*1.08&&g>bl*1.04)return "green";
        return "neutral";
    }
    sealed class SlotMuseumResponse {public SlotMuseumRecord data{get;set;}}
    sealed class SlotMuseumRecord {public int id{get;set;}public bool is_public_domain{get;set;}public string image_id{get;set;}}
    static SlotWallItem SlotMuseumItem(int id,string token,string name,string artist,int width,int height){
        var prefix="https://www.artic.edu/iiif/2/"+token+"/full/";
        return new SlotWallItem{Key="aic:"+id,Museum=id,MuseumImage=token,Title=name,Artist=artist+" · Art Institute of Chicago",License="Public domain",
            Page="https://api.artic.edu/api/v1/artworks/"+id,Thumb=prefix+"640,/0/default.jpg",Original=prefix+"3840,/0/default.jpg",Width=width,Height=height};
    }
    static SlotWallItem[] SlotMuseumSelection(){
        // Verified item records: https://api.artic.edu/api/v1/artworks/{id}, is_public_domain=true.
        // Width and height are the source scan dimensions; the IIIF request is limited to 3840 px in width.
        return new[]{
            SlotMuseumItem(24645,"b3974542-b9b4-7568-fc4b-966738f61d78",L("Большая волна в Канагаве","The Great Wave"),L("Кацусика Хокусай","Katsushika Hokusai"),6679,4577),
            SlotMuseumItem(27992,"2d484387-2509-5e8e-2c43-22f9981972eb",L("Воскресный день на острове Гранд-Жатт","A Sunday on La Grande Jatte"),L("Жорж Сёра","Georges Seurat"),9310,6237),
            SlotMuseumItem(28560,"6644829f-f292-c5c4-a73c-0356a6fdbf0d",L("Спальня в Арле","The Bedroom"),L("Винсент ван Гог","Vincent van Gogh"),12614,9875)
        };
    }
    static Uri SlotWallThumbnail(SlotWallItem i){
        return i.Museum>0?SlotWallUri(i.Thumb,"www.artic.edu","/iiif/2/"):SlotWallUri(i.Thumb,"upload.wikimedia.org","/wikipedia/commons/thumb/");
    }
    static Uri SlotWallSourcePage(SlotWallItem i){
        if(i.Museum>0)return SlotWallUri(i.Page,"api.artic.edu","/api/v1/artworks/");
        return SlotWallUri(i.Page,"commons.wikimedia.org","/wiki/File:");
    }
    static async Task<BitmapSource> SlotMuseumVerifyApply(SlotWallItem item,CancellationToken cancel){
        var fixedItem=SlotMuseumSelection().FirstOrDefault(i=>i.Museum==item.Museum);
        if(fixedItem==null)throw new IOException("Unknown museum wallpaper.");
        var metadata=await SlotWallDownload(SlotWallSourcePage(fixedItem),1024*1024,cancel);
        var record=new JavaScriptSerializer{MaxJsonLength=1024*1024,RecursionLimit=30}.Deserialize<SlotMuseumResponse>(Encoding.UTF8.GetString(metadata));
        if(record==null||record.data==null||record.data.id!=fixedItem.Museum||!record.data.is_public_domain||record.data.image_id!=fixedItem.MuseumImage)
            throw new IOException("Museum no longer confirms public domain.");
        var bytes=await SlotWallDownload(SlotWallUri(fixedItem.Original,"www.artic.edu","/iiif/2/"),SlotWallImageCap,cancel);
        var art=DecodeSlotWall(bytes,3840);
        if(art==null||art.PixelWidth<1200||art.PixelWidth>3840||Math.Abs((double)art.PixelWidth/art.PixelHeight-(double)fixedItem.Width/fixedItem.Height)>.01)
            throw new IOException("Museum file dimensions were not expected.");
        return art;
    }

    static SlotWallItem[] SlotWallLocal(){
        var builtins=new List<SlotWallItem>{
            new SlotWallItem{Key="slot:1",Local=1,Title=L("Тихий океан","Quiet Ocean"),Artist="Slot",License=L("Оригинал Slot","Slot original"),Width=3840,Height=2160,Color="dark"},
            new SlotWallItem{Key="slot:2",Local=2,Title=L("Золотой час","Golden Hour"),Artist="Slot",License=L("Оригинал Slot","Slot original"),Width=3840,Height=2160,Color="warm"},
            new SlotWallItem{Key="slot:3",Local=3,Title=L("Озеро в тумане","Lake Mist"),Artist="Slot",License=L("Оригинал Slot","Slot original"),Width=3840,Height=2160,Color="green"}
        };
        for(int i=0;i<SlotWallDesigns.Length;i++){
            int id=i+4;var design=SlotWallDesigns[i];
            builtins.Add(new SlotWallItem{Key="slot:"+id.ToString(CultureInfo.InvariantCulture),Local=id,Title=L(design[0],design[1]),
                Artist="Slot",License=L("Оригинал Slot","Slot original"),Width=3840,Height=2160,Color=design[4]});
        }
        return builtins.ToArray();
    }
    // ID = 4 + array index: append new designs rather than moving any existing favorite.
    static readonly string[][] SlotWallDesigns={
        new[]{"Орбита · Нептун","Orbit · Neptune","#081427","#3976AD","cool"},
        new[]{"Орбита · Титан","Orbit · Titan","#281723","#C97A60","warm"},
        new[]{"Орбита · Туманность","Orbit · Nebula","#100B28","#8455CB","dark"},
        new[]{"Орбита · Полярис","Orbit · Polaris","#08171C","#4A9A94","cool"},
        new[]{"Орбита · Пепел","Orbit · Ash","#12151D","#898FA0","neutral"},
        new[]{"Орбита · Пион","Orbit · Peony","#260D29","#E07BB6","warm"},
        new[]{"Горизонт · Изумруд","Horizon · Emerald","#091D1C","#559C78","green"},
        new[]{"Горизонт · Ледник","Horizon · Glacier","#16243E","#8DB9D9","cool"},
        new[]{"Горизонт · Сумерки","Horizon · Dusk","#1A1332","#B6759E","dark"},
        new[]{"Горизонт · Барханы","Horizon · Dunes","#352022","#C88056","warm"},
        new[]{"Горизонт · Фьорд","Horizon · Fjord","#101F2C","#739DAB","cool"},
        new[]{"Горизонт · Обсидиан","Horizon · Obsidian","#101119","#41454F","dark"},
        new[]{"Стекло · Кобальт","Glass · Cobalt","#071631","#397EE4","cool"},
        new[]{"Стекло · Олива","Glass · Olive","#152023","#86966B","green"},
        new[]{"Стекло · Медь","Glass · Copper","#261B27","#BA7555","warm"},
        new[]{"Стекло · Сирень","Glass · Lilac","#1B1634","#9F8AD8","cool"},
        new[]{"Стекло · Графит","Glass · Graphite","#11151D","#75808D","neutral"},
        new[]{"Стекло · Мята","Glass · Mint","#09252A","#72C4B1","green"}
    };
    static int SlotWallNativeId(string key){
        int id;return key!=null&&key.StartsWith("slot:",StringComparison.Ordinal)&&
            Int32.TryParse(key.Substring(5),NumberStyles.None,CultureInfo.InvariantCulture,out id)&&id>=1&&id<=3+SlotWallDesigns.Length&&
            key=="slot:"+id.ToString(CultureInfo.InvariantCulture)?id:0;
    }
    static void DrawSlotWallDesign(DrawingContext dc,int mode,int w,int h){
        int index=mode-4;
        var design=SlotWallDesigns[index];
        var a=(Color)ColorConverter.ConvertFromString(design[2]);var b=(Color)ColorConverter.ConvertFromString(design[3]);
        dc.DrawRectangle(new LinearGradientBrush(a,Color.FromRgb((byte)(a.R*.58+b.R*.42),(byte)(a.G*.58+b.G*.42),(byte)(a.B*.58+b.B*.42)),32),null,new Rect(0,0,w,h));
        var shade=new SolidColorBrush(Color.FromArgb(65,4,9,20));
        var spark=new SolidColorBrush(Color.FromArgb(118,216,231,247));
        var airy=new SolidColorBrush(Color.FromArgb(43,b.R,b.G,b.B));
        if(index<6){
            var random=new Random(4241+index);
            for(int j=0;j<90;j++){
                double x=random.NextDouble()*w,y=random.NextDouble()*h,r=(.0004+random.NextDouble()*.0012)*w;
                dc.DrawEllipse(j%4==0?spark:airy,null,new Point(x,y),r,r);
            }
            var center=new Point(w*(.62+index*.024),h*(.47+(index%3)*.035));
            double r0=h*(.21+index*.015);
            dc.PushTransform(new RotateTransform(-21+index*4,center.X,center.Y));
            for(int j=0;j<4;j++)dc.DrawEllipse(null,new Pen(airy,w*.0013),center,r0*(1.38+j*.29),r0*(.39+j*.07));
            dc.Pop();
            var sphere=new RadialGradientBrush(b,a){GradientOrigin=new Point(.25,.22)};dc.DrawEllipse(sphere,new Pen(airy,w*.0008),center,r0,r0);
        }else if(index<12){
            var glow=new RadialGradientBrush(Color.FromArgb(194,b.R,b.G,b.B),Color.FromArgb(0,b.R,b.G,b.B));
            var center=new Point(w*(.61+((index-6)%3)*.085),h*.46);
            dc.DrawEllipse(glow,null,center,h*.63,h*.41);
            for(int layer=0;layer<5;layer++){
                var geom=new StreamGeometry();
                using(var path=geom.Open()){
                    path.BeginFigure(new Point(0,h),true,true);
                    for(int step=0;step<=20;step++){
                        double x=step/20d;
                        double y=.53+layer*.091+Math.Sin(x*(6.4+layer)+index)*.078+Math.Sin(x*(17+layer)+layer*2)*.036;
                        path.LineTo(new Point(x*w,y*h),true,false);
                    }
                    path.LineTo(new Point(w,h),true,false);
                }
                geom.Freeze();dc.DrawGeometry(shade,null,geom);
            }
        }else{
            for(int j=0;j<6;j++){
                var center=new Point(w*(.73+j*.044),h*(.55+(index%3)*.06-j*.046));
                var rect=new Rect(center.X-w*.23,center.Y-h*.20,w*.46,h*.40);
                dc.PushTransform(new RotateTransform(-25+(index%6)*3-j*3,center.X,center.Y));
                dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromArgb(64,b.R,b.G,b.B),Color.FromArgb(3,b.R,b.G,b.B),21),
                    new Pen(airy,w*.001),rect,h*.055,h*.055);
                dc.Pop();
            }
        }
    }
    static BitmapSource SlotWallLocalBitmap(int mode,bool original){
        int w=original?3840:520,h=original?2160:293;
        Color a=(Color)ColorConverter.ConvertFromString(mode==1?"#0B172C":mode==2?"#483346":"#172E32");
        Color b=(Color)ColorConverter.ConvertFromString(mode==1?"#2D517A":mode==2?"#CC886C":"#678A7D");
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            if(mode>=4&&mode-4<SlotWallDesigns.Length)DrawSlotWallDesign(dc,mode,w,h);
            else{
            dc.DrawRectangle(new LinearGradientBrush(a,b,78),null,new Rect(0,0,w,h));
            for(int k=0;k<6;k++){
                var geom=new StreamGeometry();
                using(var ctx=geom.Open()){
                    double baseY=h*(.48+k*.064);
                    ctx.BeginFigure(new Point(0,baseY+h*.12),true,true);
                    ctx.BezierTo(new Point(w*.25,baseY-h*(.21+k*.014)),new Point(w*.65,baseY+h*.22),new Point(w,baseY-h*.043),true,false);
                    ctx.LineTo(new Point(w,h),true,false);ctx.LineTo(new Point(0,h),true,false);
                }
                geom.Freeze();
                var ink=new SolidColorBrush(Color.FromArgb((byte)(27+k*7),10,20,36));ink.Freeze();
                dc.DrawGeometry(ink,null,geom);
            }
            }
        }
        var result=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        result.Render(visual);result.Freeze();return result;
    }
    static string SlotWallFavoritePath(){return Path.Combine(folder,"wallpaper-favorites-v1.json");}
    static Dictionary<string,SlotWallItem> ReadSlotWallFavorites(){
        var items=new Dictionary<string,SlotWallItem>(StringComparer.Ordinal);
        if(IsDesignPreview||IsDesignSelfTest)return items;
        try{
            var path=SlotWallFavoritePath();
            if(!DesktopWallpaperSource.NoReparsePoints(path)||!File.Exists(path)||new FileInfo(path).Length>256*1024)return items;
            var saved=new JavaScriptSerializer{MaxJsonLength=256*1024}.Deserialize<SlotWallItem[]>(File.ReadAllText(path));
            var native=SlotWallLocal();
            if(saved!=null)foreach(var x in saved.Take(64)){
                if(x==null||x.Key==null)continue;
                var museum=SlotMuseumSelection().FirstOrDefault(i=>i.Key==x.Key);
                if(museum!=null){items[museum.Key]=museum;continue;}
                if(x.PageId>0&&x.Key=="commons:"+x.PageId&&SlotWallUri(x.Page,"commons.wikimedia.org","/wiki/File:")!=null&&
                    SlotWallUri(x.Thumb,"upload.wikimedia.org","/wikipedia/commons/thumb/")!=null&&SlotWallGoodSize(x.Width,x.Height))items[x.Key]=x;
                else{
                    var id=SlotWallNativeId(x.Key);
                    if(id!=0)items[x.Key]=native[id-1];
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
        return items;
    }
    static void WriteSlotWallFavorites(Dictionary<string,SlotWallItem> items){
        if(IsDesignPreview||IsDesignSelfTest)return;
        var file=SlotWallFavoritePath();var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            var parent=Path.GetDirectoryName(folder);
            if(parent==null||!DesktopWallpaperSource.NoReparsePoints(parent))return;
            Directory.CreateDirectory(folder);
            if(!DesktopWallpaperSource.NoReparsePoints(folder)||(File.Exists(file)&&!DesktopWallpaperSource.NoReparsePoints(file)))return;
            var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(items.Values.Take(64).ToArray()));
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(bytes,0,bytes.Length);}
            if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
        }catch(IOException){}catch(UnauthorizedAccessException){}
        finally{try{if(File.Exists(temp)&&DesktopWallpaperSource.NoReparsePoints(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    Rect[] SlotWallWidgetAreas(Rect screen){
        if(screen.Width<=1||screen.Height<=1)return new Rect[0];
        var result=new List<Rect>();
        foreach(var pair in p.Layout.Where(x=>x.Value!=null&&x.Value.Visible).Take(32)){
            var pos=pair.Value;var size=StudioStartingSize(pair.Key);
            double width=pos.Width>0?pos.Width:size.Width,height=pos.Height>0?pos.Height:size.Height;
            if(Double.IsNaN(pos.X)||Double.IsNaN(pos.Y)||Double.IsInfinity(pos.X)||Double.IsInfinity(pos.Y)
               ||Double.IsNaN(width)||Double.IsNaN(height)||Double.IsInfinity(width)||Double.IsInfinity(height))continue;
            var part=new Rect(pos.X,pos.Y,width,height);part.Intersect(screen);
            if(!part.IsEmpty&&part.Width>1&&part.Height>1)
                result.Add(new Rect((part.Left-screen.Left)/screen.Width,(part.Top-screen.Top)/screen.Height,part.Width/screen.Width,part.Height/screen.Height));
        }
        return result.ToArray();
    }
    static double SlotWallClutter(BitmapSource input,Rect[] regions,double screenAspect){
        if(input==null||input.PixelWidth<1||input.PixelHeight<1||screenAspect<=0||regions==null||regions.Length==0)return 1000;
        double imageAspect=(double)input.PixelWidth/input.PixelHeight;
        double cropX=Math.Min(1,screenAspect/imageAspect),cropY=Math.Min(1,imageAspect/screenAspect);
        const int n=33;
        var reduced=new TransformedBitmap(input,new ScaleTransform((double)n/input.PixelWidth,(double)n/input.PixelHeight));
        var format=new FormatConvertedBitmap(reduced,PixelFormats.Bgra32,null,0);
        int width=format.PixelWidth,height=format.PixelHeight;
        if(width<3||height<3||width>34||height>34)return 1000;
        var pixels=new byte[width*height*4];format.CopyPixels(pixels,width*4,0);
        Func<int,int,double> light=(x,y)=>{int i=(y*width+x)*4;return .0722*pixels[i]+.7152*pixels[i+1]+.2126*pixels[i+2];};
        double energy=0;int samples=0;
        foreach(var r in regions){
            int x0=Math.Min(width-2,Math.Max(1,(int)Math.Floor((.5+cropX*(r.Left-.5))*(width-1))));
            int x1=Math.Min(width-2,Math.Max(x0,(int)Math.Ceiling((.5+cropX*(r.Right-.5))*(width-1))));
            int y0=Math.Min(height-2,Math.Max(1,(int)Math.Floor((.5+cropY*(r.Top-.5))*(height-1))));
            int y1=Math.Min(height-2,Math.Max(y0,(int)Math.Ceiling((.5+cropY*(r.Bottom-.5))*(height-1))));
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
                var a=light(x,y);
                energy+=Math.Abs(a-light(x+1,y))+Math.Abs(a-light(x,y+1));samples++;
            }
        }
        return samples==0?1000:energy/samples;
    }
    static bool SlotWallMatches(SlotWallItem i,int resolution,int aspect,int license,string color){
        if(resolution>0&&Math.Min(i.Width,i.Height)<SlotWallResolution[resolution])return false;
        double ratio=(double)i.Width/i.Height;
        if(aspect==1&&(ratio<1.6||ratio>1.91)||aspect==2&&ratio<2.10||aspect==3&&ratio>=1)return false;
        if(license==1&&i.Local==0&&!i.License.StartsWith("CC0",StringComparison.OrdinalIgnoreCase)&&!i.License.Equals("Public domain",StringComparison.OrdinalIgnoreCase))return false;
        if(license==2&&!i.License.StartsWith("CC BY",StringComparison.OrdinalIgnoreCase))return false;
        return color==null||i.Color==null||i.Color==color;
    }
    FrameworkElement BuildSlot12WallpaperCatalog(){
        var page=new DockPanel{Name="SlotOnlineWallpaperCatalog",Margin=new Thickness(10)};
        var head=new StackPanel{Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(head,Dock.Top);page.Children.Add(head);
        head.Children.Add(StudioTitle(L("Каталог обоев","Wallpaper catalog"),24));
        head.Children.Add(GuideText(L("Готовые обои Slot в 4K работают без сети. Онлайн-подборки и поиск показывают работы с проверяемыми источником и лицензией.","Slot's 4K collection works offline. Online collections and search show images with verifiable sources and licensing."),12,StudioMuted));
        var collections=new WrapPanel{Margin=new Thickness(0,7,0,2)};head.Children.Add(collections);
        var filters=new WrapPanel{Margin=new Thickness(0,7,0,4)};head.Children.Add(filters);
        var input=new TextBox{Name="WallpaperCatalogSearch",MinWidth=185,MaxLength=150,MinHeight=32,Margin=new Thickness(0,0,6,0),
            ToolTip=L("Например: горы, ночной город","For example: mountains, city at night")};filters.Children.Add(input);
        Func<string[],ComboBox> select=values=>{var box=new ComboBox{ItemsSource=values,SelectedIndex=0,MinHeight=32,Margin=new Thickness(0,0,5,0)};filters.Children.Add(box);return box;};
        var source=select(new[]{L("Коллекция Slot","Slot collection"),"Wikimedia Commons",L("Избранное","Favorites"),L("Музей Чикаго","Chicago art museum")});
        var resolution=select(new[]{L("Размер","Resolution"),"1080p+","1440p+","4K+"});
        var aspect=select(new[]{L("Пропорции","Aspect ratio"),"16:9+",L("Широкие (2.1:1+)","Ultrawide (2.1:1+)"),L("Вертикальные","Portrait")});
        var license=select(new[]{L("Любая открытая лицензия","Any open license"),L("CC0 / общественное достояние","CC0 / public domain"),"CC BY / BY-SA"});
        var color=select(new[]{L("Любой цвет","Any color"),L("Тёмные","Dark"),L("Тёплые","Warm"),L("Холодные","Cool"),L("Зелёные","Green"),L("Нейтральные","Neutral")});
        string[] colors={null,"dark","warm","cool","green","neutral"};
        var references=new WrapPanel{Margin=new Thickness(0,0,0,3)};
        var refs=new[]{
            new[]{"Openverse","https://openverse.org/"},
            new[]{"Smithsonian CC0","https://www.si.edu/openaccess"},
            new[]{"NASA Earth","https://science.nasa.gov/resource/blue-marble-2002/"}
        };
        foreach(var reference in refs){
            var link=reference[1];
            var sourceLink=StudioButton(reference[0]+" ↗",()=>{if(!IsDesignPreview&&!IsDesignSelfTest)OpenDeskLink(link);});
            sourceLink.ToolTip=L("Откроется сайт источника. Скачивание и импорт вручную.","Open the source website; download and import manually.");
            references.Children.Add(sourceLink);
        }
        head.Children.Add(references);
        var status=GuideText("",12,StudioMuted);head.Children.Add(status);
        var tiles=new WrapPanel();var scroll=new ScrollViewer{Content=tiles,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};page.Children.Add(scroll);
        var favorites=ReadSlotWallFavorites();var rows=new List<SlotWallGridItem>();var items=new List<SlotWallItem>();
        var previews=new SemaphoreSlim(2);var seen=new HashSet<string>(StringComparer.Ordinal);CancellationTokenSource current=new CancellationTokenSource();
        string next=null,last=null;bool applying=false,searching=false;
        Action paint=null,loadVisible=null;Func<bool,Task> run=null;
        bool sortForWidgets=false;
        var fitWidgets=StudioButton(L("Под мои виджеты","Match my widget layout"),()=>{
            sortForWidgets=!sortForWidgets;paint();
            var any=SlotWallWidgetAreas(RealLayoutBounds()).Length>0;
            status.Text=!sortForWidgets?L("Обычный порядок.","Normal order."):any?
                L("Менее пёстрые зоны под виджетами выше. Для остальных сначала прокрути превью.","Less busy areas under widgets rank first. Scroll the rest to load previews."):
                L("Сначала добавь виджеты на рабочий стол.","Place widgets on the desktop first.");
        });
        fitWidgets.Name="SlotWallWidgetFit";filters.Children.Add(fitWidgets);
        Action startSearch=()=>{
            if(searching)return;
            if(source.SelectedIndex==0&&SlotWallQueryText(input.Text).Length>0)source.SelectedIndex=1;
            var task=run(false);GC.KeepAlive(task);
        };
        Action showNative=()=>{
            input.Clear();
            if(source.SelectedIndex==0){var task=run(false);GC.KeepAlive(task);}
            else source.SelectedIndex=0;
        };
        collections.Children.Add(StudioButton(L("Без интернета","Offline collection"),showNative));
        foreach(var topic in WallpaperTopics){
            var selected=topic;
            var selectTopic=StudioButton(L(topic.Ru,topic.En),()=>{
                if(searching)return;
                source.SelectedIndex=1;input.Text=selected.Query;startSearch();
            });
            selectTopic.ToolTip=L("Открыть онлайн-подборку Wikimedia Commons","Browse this Wikimedia Commons collection");
            collections.Children.Add(selectTopic);
        }
        var search=StudioButton(L("Найти","Search"),startSearch,true);filters.Children.Add(search);
        var more=StudioButton(L("Дальше","More results"),()=>{var task=run(true);GC.KeepAlive(task);});more.IsEnabled=false;filters.Children.Add(more);
        Func<SlotWallItem,Task> apply=async item=>{
            if(IsDesignPreview||IsDesignSelfTest||fullscreenPaused||applying)return;
            applying=true;status.Text=L("Проверяю оригинал…","Checking the original…");
            using(var token=new CancellationTokenSource(TimeSpan.FromSeconds(40))){
                try{
                    BitmapSource image;
                    if(item.Local>0)image=SlotWallLocalBitmap(item.Local,true);else if(item.Museum>0)image=await SlotMuseumVerifyApply(item,token.Token);
                    else{
                        var data=await SlotWallGet("pageids="+item.PageId.ToString(CultureInfo.InvariantCulture),token.Token);
                        var fresh=data!=null&&data.query!=null&&data.query.pages!=null?ReadSlotWallPage(data.query.pages.FirstOrDefault()):null;
                        if(fresh==null||fresh.PageId!=item.PageId||fresh.License!=item.License||fresh.Artist!=item.Artist||fresh.Sha!=item.Sha)
                            throw new IOException("Wallpaper metadata changed.");
                        var raw=await SlotWallDownload(SlotWallUri(fresh.Original,"upload.wikimedia.org","/wikipedia/commons/"),SlotWallImageCap,token.Token);
                        if(!String.Equals(SlotWallSha(raw,fresh.Sha.Length==40),fresh.Sha,StringComparison.OrdinalIgnoreCase))throw new IOException("Wallpaper hash mismatch.");
                        image=DecodeSlotWall(raw,7680,fresh.Width,fresh.Height);
                    }
                    if(image==null||fullscreenPaused)throw new IOException("Wallpaper cannot be applied now.");
                    var result=await DesktopWallpaperInstall.ApplyBitmapAsync(image);
                    status.Text=WallpaperInstallMessage(result,false);
                }catch(Exception e){
                    if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;
                    status.Text=L("Не удалось подтвердить или применить оригинал. Заново открой результат поиска.","Could not verify or apply the original. Refresh the search result.");
                }finally{applying=false;}
            }
        };
        Func<SlotWallGridItem,CancellationToken,Task> preview=async (row,token)=>{
            if(IsDesignPreview||IsDesignSelfTest||fullscreenPaused||row.Started)return;
            row.Started=true;
            bool acquired=false;
            try{
                await previews.WaitAsync(token);acquired=true;
                token.ThrowIfCancellationRequested();
                var data=await SlotWallDownload(SlotWallThumbnail(row.Item),SlotWallThumbCap,token);
                token.ThrowIfCancellationRequested();
                var decoded=await Task.Run(()=>DecodeSlotWallThumbnail(data,token),token);
                token.ThrowIfCancellationRequested();
                if(decoded==null)return;
                row.Item.Color=decoded.Item2;row.Item.Display=decoded.Item1;
                row.Image.Source=decoded.Item1;row.Alt.Visibility=Visibility.Collapsed;
                row.Card.Visibility=SlotWallMatches(row.Item,resolution.SelectedIndex,aspect.SelectedIndex,license.SelectedIndex,colors[Math.Max(0,color.SelectedIndex)])?Visibility.Visible:Visibility.Collapsed;
            }catch(Exception e){if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;}
            finally{if(acquired)previews.Release();}
        };
        loadVisible=()=>{
            if(!scroll.IsLoaded||scroll.ActualHeight<1||fullscreenPaused)return;
            foreach(var row in rows.Where(row=>row.Item.Local==0&&!row.Started&&row.Card.IsVisible)){
                try{
                    var rect=row.Card.TransformToAncestor(scroll).TransformBounds(new Rect(0,0,row.Card.ActualWidth,row.Card.ActualHeight));
                    if(rect.Bottom>=-100&&rect.Top<=scroll.ActualHeight+130){var task=preview(row,current.Token);GC.KeepAlive(task);}
                }catch(InvalidOperationException){}
            }
        };
        paint=()=>{
            tiles.Children.Clear();rows.Clear();
            var filtered=items.Where(i=>SlotWallMatches(i,Math.Max(0,resolution.SelectedIndex),Math.Max(0,aspect.SelectedIndex),Math.Max(0,license.SelectedIndex),colors[Math.Max(0,color.SelectedIndex)]));
            if(sortForWidgets){
                var screen=RealLayoutBounds();var areas=SlotWallWidgetAreas(screen);
                if(areas.Length>0)filtered=filtered.OrderBy(item=>{
                    if(item.Local>0&&item.Display==null)item.Display=SlotWallLocalBitmap(item.Local,false);
                    return SlotWallClutter(item.Display,areas,screen.Width/screen.Height);
                });
            }
            foreach(var entry in filtered){
                var item=entry;
                var body=new StackPanel();var picture=new Grid{Height=132,Background=StudioRail,ClipToBounds=true};
                var img=new Image{Stretch=Stretch.UniformToFill};var alt=GuideText(L("Превью","Preview"),12,StudioMuted);
                alt.HorizontalAlignment=HorizontalAlignment.Center;alt.VerticalAlignment=VerticalAlignment.Center;
                if(item.Local>0&&item.Display==null)item.Display=SlotWallLocalBitmap(item.Local,false);
                if(item.Display!=null){img.Source=item.Display;alt.Visibility=Visibility.Collapsed;}
                picture.Children.Add(img);picture.Children.Add(alt);body.Children.Add(picture);
                var title=StudioTitle(item.Title,14);title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;title.ToolTip=item.Title;body.Children.Add(title);
                var author=GuideText(item.Artist+" · "+item.Width+" × "+item.Height+" · "+item.License,10,StudioMuted);author.Height=34;body.Children.Add(author);
                var buttons=new WrapPanel();body.Children.Add(buttons);
                var choose=StudioButton(L("Применить","Apply"),()=>{var task=apply(item);GC.KeepAlive(task);});choose.IsEnabled=!IsDesignPreview&&!IsDesignSelfTest;buttons.Children.Add(choose);
                var fav=StudioButton(favorites.ContainsKey(item.Key)?"♥":"♡",()=>{});
                fav.ToolTip=L("Избранное","Favorites");fav.Click+=(s,e)=>{
                    if(favorites.ContainsKey(item.Key)){favorites.Remove(item.Key);fav.Content="♡";}
                    else if(favorites.Count<64){favorites[item.Key]=item;fav.Content="♥";}
                    WriteSlotWallFavorites(favorites);
                    if(source.SelectedIndex==2){items=favorites.Values.ToList();paint();}
                };buttons.Children.Add(fav);
                var article=SlotWallSourcePage(item);
                var rights=SlotWallUri(item.LicenseUrl,"creativecommons.org","/");
                if(rights!=null)buttons.Children.Add(StudioButton("CC",()=>{if(!IsDesignPreview&&!IsDesignSelfTest)OpenDeskLink(rights.AbsoluteUri);}));
                if(article!=null)buttons.Children.Add(StudioButton(L("Источник","Source"),()=>{if(!IsDesignPreview&&!IsDesignSelfTest)OpenDeskLink(article.AbsoluteUri);}));
                var card=StudioCard(body,9);card.Width=252;card.Margin=new Thickness(0,0,9,9);tiles.Children.Add(card);
                var row=new SlotWallGridItem{Item=item,Card=card,Image=img,Alt=alt,Started=item.Display!=null};rows.Add(row);
                card.Loaded+=(s,e)=>loadVisible();
            }
        };
        run=async append=>{
            if(searching||fullscreenPaused)return;
            if(!append){current.Cancel();current.Dispose();current=new CancellationTokenSource();next=null;seen.Clear();items.Clear();}
            var token=current.Token;
            int mode=source.SelectedIndex;
            var query=SlotWallQueryText(input.Text);
            int size=Math.Max(0,resolution.SelectedIndex);
            var signature=query+"|"+size.ToString(CultureInfo.InvariantCulture);
            if(mode!=1){
                var local=mode==2?favorites.Values.ToArray():mode==3?SlotMuseumSelection():SlotWallLocal();
                var tokens=SlotWallTokens(input.Text);
                items=local.Where(i=>tokens.All(t=>(i.Title+" "+i.Artist).IndexOf(t,StringComparison.CurrentCultureIgnoreCase)>=0)).ToList();
                paint();more.IsEnabled=false;
                status.Text=L("Результатов: ","Results: ")+items.Count.ToString(CultureInfo.CurrentCulture);return;
            }
            if(IsDesignPreview||IsDesignSelfTest){status.Text=L("Поиск по сети не запускается в режиме предпросмотра.","Online search does not run in preview mode.");return;}
            if(query.Length==0){status.Text=L("Введи тему и нажми «Найти».","Enter a topic and click Search.");paint();return;}
            if(append&&(next==null||last!=signature))return;
            last=signature;
            searching=true;source.IsEnabled=resolution.IsEnabled=search.IsEnabled=more.IsEnabled=collections.IsEnabled=false;status.Text=L("Ищу в Wikimedia Commons…","Searching Wikimedia Commons…");
            try{
                int offset=append?Int32.Parse(next,CultureInfo.InvariantCulture):0;
                int before=items.Count;
                for(int batch=0;batch<SlotWallPagesPerAction;batch++){
                    var reply=await SlotWallGet(SlotWallSearchRequest(query,size,offset),token);
                    if(token.IsCancellationRequested)return;
                    var result=reply!=null&&reply.query!=null?reply.query.pages:null;
                    if(result!=null)foreach(var resultPage in result.Where(x=>x!=null).OrderBy(x=>x.index)){
                        var found=ReadSlotWallPage(resultPage);
                        if(found!=null&&items.Count<SlotWallMaxResults&&seen.Add(found.Sha))items.Add(found);
                    }
                    next=items.Count<SlotWallMaxResults?SlotWallNext(reply,offset):null;
                    if(next==null||items.Count-before>=10)break;
                    offset=Int32.Parse(next,CultureInfo.InvariantCulture);
                }
                paint();
                status.Text=items.Count==0?L("Нет подходящих работ. Попробуй другую тему или ослабь фильтры.","No qualifying images. Try another collection or relax the filters."):
                    L("Загружено: ","Loaded: ")+items.Count+L(" · показываются подходящие под фильтры"," · showing images that pass the filters");
            }catch(Exception e){
                if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;
                if(!token.IsCancellationRequested){
                    paint();
                    status.Text=L("Wikimedia не ответила. Повтори поиск или открой коллекцию «Без интернета».",
                        "Wikimedia did not respond. Retry or switch to the Offline collection.");
                }
            }finally{searching=false;source.IsEnabled=resolution.IsEnabled=search.IsEnabled=collections.IsEnabled=true;more.IsEnabled=next!=null;}
        };
        input.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter){startSearch();e.Handled=true;}};
        source.SelectionChanged+=(s,e)=>{
            if(searching){current.Cancel();return;}
            if(source.SelectedIndex==1){items.Clear();paint();next=null;more.IsEnabled=false;status.Text=L("Введи тему и нажми «Найти».","Enter a topic and click Search.");}
            else {var task=run(false);GC.KeepAlive(task);}
        };
        resolution.SelectionChanged+=(s,e)=>{
            // A higher/lower size filter changes the Wikimedia search itself; do not append an old page.
            if(source.SelectedIndex==1&&!searching&&SlotWallQueryText(input.Text).Length>0){var task=run(false);GC.KeepAlive(task);}
            else paint();
        };
        foreach(var selector in new[]{aspect,license,color})selector.SelectionChanged+=(s,e)=>paint();
        scroll.ScrollChanged+=(s,e)=>loadVisible();
        page.Unloaded+=(s,e)=>current.Cancel();
        var initial=run(false);GC.KeepAlive(initial);
        return page;
    }
    void CheckSlot12WallpaperCatalog(){
        CheckStudio(SlotWallQueryText("Ночь, горы; лес")=="night mountains forest","Wallpaper queries normalize Russian keywords safely");
        CheckStudio(SlotWallUri("https://upload.wikimedia.org.evil.test/wikipedia/commons/x","upload.wikimedia.org","/wikipedia/commons/")==null&&
            SlotWallUri("https://bad@upload.wikimedia.org/wikipedia/commons/x","upload.wikimedia.org","/wikipedia/commons/")==null,"Wallpaper hosts and paths are allowlisted exactly");
        CheckStudio(SlotMuseumSelection().Length==3&&SlotMuseumSelection().All(i=>i.License=="Public domain"&&i.Width>3840&&SlotWallThumbnail(i)!=null&&SlotWallSourcePage(i)!=null&&SlotWallMatches(i,3,0,1,null)),
            "Chicago artworks have curated public-domain records and safe official IIIF links");
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{27,51,221,255},4)));
        byte[] previewBytes;
        using(var stream=new MemoryStream()){encoder.Save(stream);previewBytes=stream.ToArray();}
        var preview=Task.Run(()=>DecodeSlotWallThumbnail(previewBytes,CancellationToken.None)).GetAwaiter().GetResult();
        CheckStudio(preview!=null&&preview.Item1.IsFrozen&&preview.Item1.PixelWidth==1&&preview.Item2=="warm",
            "Wallpaper thumbnails and their color can be decoded on a worker and displayed on the UI");
        using(var cancelled=new CancellationTokenSource()){
            cancelled.Cancel();bool skipped=false;
            try{DecodeSlotWallThumbnail(previewBytes,cancelled.Token);}catch(OperationCanceledException){skipped=true;}
            CheckStudio(skipped,"Cancelled thumbnail requests skip decoding");
        }
        var dry=SlotWallLocal();var sample=SlotWallLocalBitmap(1,false);
        CheckStudio(dry.Length==21&&dry.Select(x=>x.Key).Distinct().Count()==21&&sample.PixelWidth==520&&sample.IsFrozen&&
            dry.All(x=>x.Width==3840&&x.Height==2160&&SlotWallNativeId(x.Key)==x.Local)&&SlotWallNativeId("slot:022")==0&&SlotWallNativeId("slot:22")==0,
            "Offline collection has 21 stable, restorable 4K favorites");
        byte[] first=new byte[4],second=new byte[4],third=new byte[4];
        SlotWallLocalBitmap(4,false).CopyPixels(new Int32Rect(100,50,1,1),first,4,0);
        SlotWallLocalBitmap(10,false).CopyPixels(new Int32Rect(100,50,1,1),second,4,0);
        SlotWallLocalBitmap(16,false).CopyPixels(new Int32Rect(100,50,1,1),third,4,0);
        CheckStudio(!first.SequenceEqual(second)&&!first.SequenceEqual(third)&&!second.SequenceEqual(third),
            "Orbit, Horizon and Glass render distinct swatches offline");
        var search=Uri.UnescapeDataString(SlotWallSearchRequest(WallpaperTopics[0].Query,3,20));
        var response=new SlotWallReply{@continue=new Dictionary<string,object>{{"gsroffset",40}}};
        CheckStudio(WallpaperTopics.Length>=8&&search.Contains("nebula Hubble filew:>2160 fileh:>2160")&&search.EndsWith("gsroffset=20",StringComparison.Ordinal)&&
            SlotWallNext(response,20)=="40"&&SlotWallNext(response,40)==null,
            "Discovery topics search at the requested size and only follow forward-moving bounded cursors");
        CheckStudio(SlotWallSha(Encoding.ASCII.GetBytes("abc"),true)=="a9993e364706816aba3e25717850c26c9cd0d89d"&&
            SlotWallSha(Encoding.ASCII.GetBytes("abc"),false).Length==31,"Wallpaper integrity uses the official SHA-1 representation");
        var info=new SlotWallInfo{url="https://upload.wikimedia.org/wikipedia/commons/a/a0/Fixture.jpg",thumburl="https://upload.wikimedia.org/wikipedia/commons/thumb/a/a0/Fixture.jpg/640px-Fixture.jpg",
            descriptionurl="https://commons.wikimedia.org/wiki/File:Fixture.jpg",width=2400,height=1400,size=40000,mime="image/jpeg",sha1="a9993e364706816aba3e25717850c26c9cd0d89d",
            extmetadata=new Dictionary<string,SlotWallValue>{{"Artist",new SlotWallValue{value="<b>Artist</b>"}},{"LicenseShortName",new SlotWallValue{value="CC BY 4.0"}},{"LicenseUrl",new SlotWallValue{value="https://creativecommons.org/licenses/by/4.0/"}}}};
        var exact=new SlotWallPage{pageid=21,title="File:Fixture.jpg",imageinfo=new[]{info}};
        CheckStudio(ReadSlotWallPage(exact)!=null&&ReadSlotWallPage(exact).Artist=="Artist","Wallpaper card carries verified source and author");
        info.extmetadata["Restrictions"]=new SlotWallValue{value="personality"};
        CheckStudio(ReadSlotWallPage(exact)==null,"Uncertain reuse rights exclude a wallpaper instead of assuming permission");
    }
}
