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
    const int SlotWallPageSize=20,SlotWallMaxResults=240,SlotWallPagesPerAction=3,SlotWallDiscoverLimit=240,SlotWallCachedPreviews=48,SlotWallThumbCap=900000,SlotWallImageCap=24*1024*1024;
    static readonly int[] SlotWallResolution={0,1080,1440,2160};
    sealed class SlotWallTopic {
        public readonly string Ru,En,Query;
        public SlotWallTopic(string ru,string en,string query){Ru=ru;En=en;Query=query;}
    }
    static readonly SlotWallTopic[] WallpaperTopics={
        new SlotWallTopic("Зимний вайб","Winter vibes","winter snow landscape"),
        new SlotWallTopic("Ночь в Токио","Tokyo at night","Tokyo night"),
        new SlotWallTopic("Машины","Cars","sports cars"),
        new SlotWallTopic("Космос","Space","nebula Hubble"),
        new SlotWallTopic("Северное сияние","Aurora","aurora borealis"),
        new SlotWallTopic("Ночной город","City at night","city skyline night"),
        new SlotWallTopic("Горы","Mountains","mountain landscape"),
        new SlotWallTopic("Туманный лес","Misty forests","fog forest"),
        new SlotWallTopic("Океан","Ocean","ocean waves aerial"),
        new SlotWallTopic("Дюны","Dunes","desert sand dunes"),
        new SlotWallTopic("Абстракция","Abstract","abstract fractal"),
        new SlotWallTopic("Водопады","Waterfalls","waterfall long exposure"),
        new SlotWallTopic("Скалистые берега","Coastlines","rocky coast sea"),
        new SlotWallTopic("Зимние пейзажи","Winter","winter snow landscape"),
        new SlotWallTopic("Орбитальные снимки","Earth from orbit","earth iss orbit photograph"),
        new SlotWallTopic("Сады Японии","Japanese gardens","Japanese garden autumn"),
        new SlotWallTopic("Архитектура","Architecture","modern architecture facade"),
        new SlotWallTopic("Вулканы","Volcanoes","volcano crater landscape"),
        new SlotWallTopic("Ледники","Glaciers","glacier ice landscape"),
        new SlotWallTopic("Млечный Путь","Milky Way","Milky Way panorama"),
        new SlotWallTopic("Вечерние отражения","Reflections","city lights water reflection")
    };
    static readonly string[] SlotWallPhotoCategories={
        "Featured pictures of landscapes","Featured pictures of cityscapes","Featured pictures of forests",
        "Featured pictures of lakes","Featured pictures of sunsets","Featured pictures of bridges","Featured pictures of architecture"
    };
    sealed class SlotWallDiscoverCursor {
        readonly int[] offsets;
        int position;
        public SlotWallDiscoverCursor(int count=0){offsets=new int[count>0?count:WallpaperTopics.Length];}
        public int Topic(){
            for(int i=0;i<offsets.Length;i++){int topic=(position+i)%offsets.Length;if(offsets[topic]>=0)return topic;}
            return -1;
        }
        public int Offset(int topic){return offsets[topic];}
        public void Advance(int topic,string next){
            offsets[topic]=next==null?-1:Int32.Parse(next,CultureInfo.InvariantCulture);
            position=(topic+1)%offsets.Length;
        }
    }
    static readonly HttpClient SlotWallHttp=MakeSlotWallClient();
    static readonly Dictionary<string,string> SlotWallRussian=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
        {"космос","space"},{"горы","mountains"},{"гора","mountain"},{"лес","forest"},{"ночь","night"},{"город","city"},
        {"океан","ocean"},{"море","sea"},{"дождь","rain"},{"снег","snow"},{"закат","sunset"},{"рассвет","sunrise"},
        {"минимализм","minimalism"},{"минималистичный","minimalist"},{"небо","sky"},{"неба","sky"},{"простор","open"},{"горизонт","horizon"},{"рисованные","illustration"},{"рисованный","illustration"},{"пустыня","desert"},{"туман","mist"},{"звёзды","stars"},{"звезды","stars"},
        {"абстракция","abstract"},{"синий","blue"},{"тёмный","dark"},{"темный","dark"},{"зелёный","green"},{"черный","black"},
        {"нось","night"},{"ночью","night"},{"ночной","night"},{"ночная","night"},{"токио","Tokyo"},{"сеул","Seoul"},
        {"япония","Japan"},{"луна","moon"},{"зима","winter"},{"зимой","winter"},{"зимний","winter"},{"зимняя","winter"},
        {"зимние","winter"},{"снежный","snow"},{"снежная","snow"},
        {"машины","cars"},{"машина","car"},{"авто","cars"},{"автомобиль","car"},{"автомобили","cars"},
        {"дрифт","drift"},{"гоночные","racing"},{"неон","neon"},{"неоновый","neon"},{"киберпанк","cyberpunk"},
        {"аниме","anime"},{"арт","art"},{"животные","animals"},{"кот","cat"},{"коты","cats"},{"собаки","dogs"},
        {"пейзаж","landscape"},{"пейзажи","landscape"},{"природа","nature"},{"осень","autumn"},{"осенний","autumn"},
        {"лето","summer"},{"весна","spring"},{"цветы","flowers"},{"пляж","beach"},{"волны","waves"},{"дюны","dunes"},
        {"париж","Paris"},{"москва","Moscow"},{"северное","northern"},{"сияние","lights"},{"эстетика",""},{"вайб",""},
        {"на",""},{"в",""},{"для",""},{"обои",""},{"картинки",""},{"wallpaper",""},{"wallpapers",""},{"vibes",""},{"wallpaper4k",""}
    };
    sealed class SlotWallItem {
        public string Key{get;set;} public string Title{get;set;} public string Artist{get;set;} public string License{get;set;}
        public string LicenseUrl{get;set;} public string Page{get;set;} public string Original{get;set;} public string Thumb{get;set;}
        public string Sha{get;set;} public string Color{get;set;} public int Width{get;set;} public int Height{get;set;}
        public int PageId{get;set;} public int Local{get;set;} public int Museum{get;set;} public string MuseumImage{get;set;}
        public string OpenverseId{get;set;} public string OpenverseSource{get;set;}
        public bool CatalogCropWide{get;set;}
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
    sealed class SlotWallGridItem {
        public SlotWallItem PreviewItem;
        public Border Card;
        public Image Image;
        public TextBlock Alt;
        public bool Started;
        public void BindPreview(){
            var preview=PreviewItem.Display;
            Image.Source=preview;
            Alt.Visibility=preview==null?Visibility.Visible:Visibility.Collapsed;
            Started=preview!=null;
        }
    }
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
    static Uri SlotWallCommonsThumb(string value){
        const string prefix="/wikipedia/commons/thumb/";
        var uri=SlotWallUri(value,"thumb.wikimedia.org",prefix)??SlotWallUri(value,"upload.wikimedia.org",prefix);
        if(uri==null)return null;
        return new UriBuilder(uri){Query="",Fragment=""}.Uri;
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
        if(tokens.Contains("много")&&tokens.Contains("неба"))tokens=tokens.Where(x=>x!="много").Concat(new[]{"простор"}).ToArray();
        var translated=tokens.Select(w=>{string value;return SlotWallRussian.TryGetValue(w,out value)?value:w;}).Where(w=>w.Length>0).ToArray();
        // Keep arbitrary words, names, product models and scripts; drop only generic search filler.
        if(translated.Length==0)return String.Join(" ",tokens);
        if(translated.Length==1&&translated[0]=="winter"&&tokens.Contains("вайб"))return "winter snow landscape";
        return String.Join(" ",translated.Distinct(StringComparer.OrdinalIgnoreCase));
    }
    static Uri SlotWallExternalSearch(string provider,string input,bool wide=false){
        var raw=SlotWallText(input,150);
        if(SlotWallTokens(raw).Length==0)return null;
        var translated=SlotWallQueryText(raw);
        if(wide){raw+=" 16:9 wallpaper";translated+=" 16:9 wallpaper";}
        string target;
        switch(provider){
            case "Pinterest":target="https://www.pinterest.com/search/pins/?q="+Uri.EscapeDataString(raw);break;
            case "Openverse":target="https://openverse.org/search/image?q="+Uri.EscapeDataString(translated);break;
            case "Flickr":target="https://www.flickr.com/search/?text="+Uri.EscapeDataString(translated);break;
            case "Unsplash":
                var slug=String.Join("-",SlotWallTokens(translated).Concat(wide?new[]{"16","9","wallpaper"}:new string[0]).Distinct().Select(Uri.EscapeDataString));
                if(slug.Length==0)return null;
                target="https://unsplash.com/s/photos/"+slug;break;
            default:return null;
        }
        return new Uri(target,UriKind.Absolute);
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
        var thumb=SlotWallCommonsThumb(i.thumburl);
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
        var terms=query+" filew:>"+(Math.Max(700,minimum)-1).ToString(CultureInfo.InvariantCulture)+
            " fileh:>"+(Math.Max(450,minimum)-1).ToString(CultureInfo.InvariantCulture)+
            " filew:<7681 fileh:<7681 -filemime:svg -filemime:pdf -filemime:tiff -filemime:gif -filemime:webm";
        return "generator=search&gsrnamespace=6&gsrlimit="+SlotWallPageSize.ToString(CultureInfo.InvariantCulture)+
            "&gsrsearch="+Uri.EscapeDataString(terms)+"&gsroffset="+offset.ToString(CultureInfo.InvariantCulture);
    }
    static string SlotWallPhotoRequest(int topic,string query,int resolution,int offset){
        int minimum=Math.Max(1440,SlotWallResolution[Math.Max(0,Math.Min(SlotWallResolution.Length-1,resolution))]);
        string terms="incategory:\""+SlotWallPhotoCategories[topic]+"\" "+
            (String.IsNullOrEmpty(query)?"":SlotWallQueryText(query)+" ")+
            "filew:>"+(minimum-1).ToString(CultureInfo.InvariantCulture)+" fileh:>"+(minimum-1).ToString(CultureInfo.InvariantCulture)+
            " filew:<7681 fileh:<7681 filemime:jpeg";
        return "generator=search&gsrnamespace=6&gsrlimit="+SlotWallPageSize.ToString(CultureInfo.InvariantCulture)+
            "&gsrsearch="+Uri.EscapeDataString(terms)+"&gsroffset="+offset.ToString(CultureInfo.InvariantCulture);
    }
    static bool SlotWallPhotoSize(SlotWallItem i,int resolution){
        return Math.Min(i.Width,i.Height)>=(resolution==3?2160:1440)&&Math.Max(i.Width,i.Height)>=(resolution==3?3840:2560);
    }
    static string SlotWallNext(SlotWallReply reply,int previous=0){
        object token;int offset;
        return reply!=null&&reply.@continue!=null&&reply.@continue.TryGetValue("gsroffset",out token)&&
            Int32.TryParse(Convert.ToString(token,CultureInfo.InvariantCulture),out offset)&&offset>previous&&offset<=800?offset.ToString(CultureInfo.InvariantCulture):null;
    }
    static BitmapSource DecodeSlotWall(byte[] data,int maximum,int? sourceWidth=null,int? sourceHeight=null){
        if(data==null||data.Length<8)return null;
        using(var input=new MemoryStream(data,false))return DecodeSlotWallStream(input,maximum,sourceWidth,sourceHeight);
    }
    static BitmapSource DecodeSlotWallStream(Stream input,int maximum,int? sourceWidth=null,int? sourceHeight=null,bool pngOnly=false){
        var head=new byte[8];
        if(input.Read(head,0,head.Length)!=head.Length)return null;
        bool jpg=!pngOnly&&head[0]==255&&head[1]==216&&head[2]==255;
        bool png=head[0]==137&&head[1]==80&&head[2]==78&&head[3]==71&&head[4]==13&&head[5]==10&&head[6]==26&&head[7]==10;
        if(!jpg&&!png)return null;
        input.Position=0;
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
    static Tuple<BitmapSource,string> SlotWallThumbnailResult(BitmapSource thumbnail,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        return thumbnail==null?null:Tuple.Create(thumbnail,SlotWallColor(thumbnail));
    }
    static Tuple<BitmapSource,string> DecodeSlotWallThumbnail(byte[] data,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        return SlotWallThumbnailResult(DecodeSlotWall(data,640),cancel);
    }
    static Tuple<BitmapSource,string> ReadSlotWallThumbnailFile(string path,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        if(String.IsNullOrEmpty(path)||!DesktopWallpaperSource.NoReparsePoints(path))return null;
        using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
            // Match the existing private catalog's maximum saved PNG size.
            if(input.Length<8||input.Length>128L*1024*1024)return null;
            return SlotWallThumbnailResult(DecodeSlotWallStream(input,640,pngOnly:true),cancel);
        }
    }
    static Tuple<BitmapSource,string> ReadDownloadedSlotWallThumbnail(SlotWallItem item,CancellationToken cancel){
        cancel.ThrowIfCancellationRequested();
        var digest=CatalogWallpaperDigest(item);
        if(!DesktopWallpaperInstall.CatalogWallpaperDownloaded(item.PageId,digest))return null;
        return ReadSlotWallThumbnailFile(DesktopWallpaperInstall.CatalogWallpaperPath(item.PageId,digest),cancel);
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
    sealed class SlotOpenverseReply {public SlotOpenverseRecord[] results{get;set;} public string next{get;set;}}
    sealed class SlotOpenverseRecord{
        public string id{get;set;} public string title{get;set;} public string creator{get;set;} public string source{get;set;}
        public string foreign_landing_url{get;set;} public string license{get;set;} public string license_url{get;set;}
        public int? width{get;set;} public int? height{get;set;} public bool? mature{get;set;}
    }
    static Uri SlotOpenverseThumb(string id){
        Guid parsed;
        return Guid.TryParseExact(id,"D",out parsed)?new Uri("https://api.openverse.org/v1/images/"+parsed.ToString("D")+"/thumb/"):null;
    }
    static Uri SlotOpenverseLanding(string source,string url){
        if(source=="flickr"){
            var photo=SlotWallUri(url,"www.flickr.com","/photos/");
            return photo!=null&&Regex.IsMatch(photo.AbsolutePath,@"\A/photos/[a-zA-Z0-9_@.-]+/[0-9]+/?\z")?new Uri(photo.GetLeftPart(UriPartial.Path)):null;
        }
        if(source=="stocksnap"){
            var photo=SlotWallUri(url,"stocksnap.io","/photo/");
            return photo!=null&&Regex.IsMatch(photo.AbsolutePath,@"\A/photo/[a-zA-Z0-9-]+/?\z")?new Uri(photo.GetLeftPart(UriPartial.Path)):null;
        }
        return null;
    }
    static SlotWallItem ReadSlotOpenverseRecord(SlotOpenverseRecord value){
        if(value==null||value.mature!=false||!value.width.HasValue||!value.height.HasValue)return null;
        var thumb=SlotOpenverseThumb(value.id);var page=SlotOpenverseLanding(value.source,value.foreign_landing_url);
        var rights=SlotWallUri(value.license_url,"creativecommons.org","/");
        int width=value.width.Value,height=value.height.Value;
        if(thumb==null||page==null||rights==null||!SlotWallGoodSize(width,height)||width<700||height<450)return null;
        bool cc0=value.license=="cc0"&&rights.AbsolutePath=="/publicdomain/zero/1.0/";
        bool by=(value.license=="by"||value.license=="by-sa")&&Regex.IsMatch(rights.AbsolutePath,@"\A/licenses/"+value.license+@"/(?:2\.0|2\.5|3\.0|4\.0)/?\z");
        string author=SlotWallText(value.creator,110);
        if(!cc0&&(!by||author.Length==0))return null;
        string provider=value.source=="flickr"?"Flickr":"StockSnap",title=SlotWallText(value.title,140);
        return new SlotWallItem{OpenverseId=value.id,OpenverseSource=value.source,Key="openverse:"+value.id,Title=title.Length>0?title:provider,
            Artist=author.Length>0?author+" · "+provider:provider,License=cc0?"CC0":value.license=="by"?"CC BY":"CC BY-SA",
            LicenseUrl=rights.AbsoluteUri,Page=page.AbsoluteUri,Thumb=thumb.AbsoluteUri,Width=width,Height=height};
    }
    static async Task<SlotOpenverseReply> SearchSlotOpenverse(string query,int quality,int page,CancellationToken cancel){
        if(page<1||page>12)return null;
        var uri=new Uri("https://api.openverse.org/v1/images/?q="+Uri.EscapeDataString(query)+"&page_size=20&page="+page.ToString(CultureInfo.InvariantCulture)+
            "&mature=false&source=flickr%2Cstocksnap&license=cc0%2Cby%2Cby-sa"+(quality>0?"&size=large":""));
        using(var shortCancel=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            shortCancel.CancelAfter(TimeSpan.FromSeconds(7));
            var bytes=await SlotWallDownload(uri,256*1024,shortCancel.Token).ConfigureAwait(false);
            return new JavaScriptSerializer{MaxJsonLength=256*1024,RecursionLimit=20}.Deserialize<SlotOpenverseReply>(Encoding.UTF8.GetString(bytes));
        }
    }
    static Uri SlotWallThumbnail(SlotWallItem i){
        if(i.OpenverseId!=null)return SlotOpenverseThumb(i.OpenverseId);
        return i.Museum>0?SlotWallUri(i.Thumb,"www.artic.edu","/iiif/2/"):SlotWallCommonsThumb(i.Thumb);
    }
    static Uri SlotWallSourcePage(SlotWallItem i){
        if(i.OpenverseId!=null)return SlotOpenverseLanding(i.OpenverseSource,i.Page);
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
        new[]{"Стекло · Мята","Glass · Mint","#09252A","#72C4B1","green"},
        new[]{"Прилив · Аквамарин","Tide · Aquamarine","#102F43","#5CAAB3","cool"},
        new[]{"Прилив · Риф","Tide · Reef","#11302E","#60A688","green"},
        new[]{"Прилив · Кармин","Tide · Carmine","#321628","#BE6276","warm"},
        new[]{"Прилив · Полночь","Tide · Midnight","#101C35","#587AAB","dark"},
        new[]{"Прилив · Туман","Tide · Mist","#2A323B","#899DAB","neutral"},
        new[]{"Прилив · Лазурь","Tide · Azure","#132342","#518EC8","cool"},
        new[]{"Затмение · Рубин","Eclipse · Ruby","#261320","#C6546D","warm"},
        new[]{"Затмение · Кварц","Eclipse · Quartz","#231C37","#C49AB9","neutral"},
        new[]{"Затмение · Уран","Eclipse · Uranus","#0B2731","#49ACAA","cool"},
        new[]{"Затмение · Янтарь","Eclipse · Amber","#251E27","#E7A463","warm"},
        new[]{"Затмение · Индиго","Eclipse · Indigo","#101128","#706AB3","dark"},
        new[]{"Затмение · Нефрит","Eclipse · Jade","#122D2A","#85AB75","green"},
        new[]{"Грани · Сапфир","Facets · Sapphire","#112645","#456DBA","cool"},
        new[]{"Грани · Малахит","Facets · Malachite","#0E2A2D","#528B72","green"},
        new[]{"Грани · Терракота","Facets · Terracotta","#382323","#BE7E73","warm"},
        new[]{"Грани · Дым","Facets · Smoke","#212332","#78808C","neutral"},
        new[]{"Грани · Космос","Facets · Cosmos","#14172C","#5E5DAB","dark"},
        new[]{"Грани · Лотос","Facets · Lotus","#271637","#B783B5","warm"},
        new[]{"Созвездие · Лира","Constellation · Lyra","#0F1D35","#6572B1","cool"},
        new[]{"Созвездие · Лебедь","Constellation · Cygnus","#182C31","#6AA99B","green"},
        new[]{"Созвездие · Орион","Constellation · Orion","#20142F","#8C6FB2","dark"},
        new[]{"Созвездие · Андромеда","Constellation · Andromeda","#301D30","#C47D87","warm"},
        new[]{"Созвездие · Пегас","Constellation · Pegasus","#152737","#6BA0AC","cool"},
        new[]{"Созвездие · Феникс","Constellation · Phoenix","#362228","#D88C60","warm"},
        new[]{"Рельеф · Песчаник","Relief · Sandstone","#362325","#C48D67","warm"},
        new[]{"Рельеф · Базальт","Relief · Basalt","#1A2028","#5E6875","neutral"},
        new[]{"Рельеф · Мох","Relief · Moss","#192D24","#7E906A","green"},
        new[]{"Рельеф · Сумрак","Relief · Twilight","#1C1931","#7A6FA2","dark"},
        new[]{"Рельеф · Ледник","Relief · Icecap","#163442","#7DB2C1","cool"},
        new[]{"Рельеф · Бореал","Relief · Boreal","#14312D","#69A586","green"},
        new[]{"Линии · Оникс","Lines · Onyx","#171820","#60646D","dark"},
        new[]{"Линии · Алой","Lines · Scarlet","#301922","#BC596D","warm"},
        new[]{"Линии · Фиалка","Lines · Violet","#201835","#8D6FB2","cool"},
        new[]{"Линии · Море","Lines · Sea","#132D3E","#6D96B4","cool"},
        new[]{"Линии · Шалфей","Lines · Sage","#202D29","#81A091","green"},
        new[]{"Линии · Платина","Lines · Platinum","#252832","#A3A8B8","neutral"}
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
        }else if(index<18){
            for(int j=0;j<6;j++){
                var center=new Point(w*(.73+j*.044),h*(.55+(index%3)*.06-j*.046));
                var rect=new Rect(center.X-w*.23,center.Y-h*.20,w*.46,h*.40);
                dc.PushTransform(new RotateTransform(-25+(index%6)*3-j*3,center.X,center.Y));
                dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromArgb(64,b.R,b.G,b.B),Color.FromArgb(3,b.R,b.G,b.B),21),
                    new Pen(airy,w*.001),rect,h*.055,h*.055);
                dc.Pop();
            }
        }else{
            int family=(index-18)/6,variant=index%6;
            var center=new Point(w*(.62+variant*.042),h*(.41+(variant%3)*.052));
            var halo=new RadialGradientBrush(Color.FromArgb(153,b.R,b.G,b.B),Color.FromArgb(0,b.R,b.G,b.B));
            dc.DrawEllipse(halo,null,center,h*.63,h*.53);
            if(family==1){
                double rad=h*(.18+variant*.014);
                dc.DrawEllipse(new RadialGradientBrush(b,Color.FromArgb(0,b.R,b.G,b.B)),null,center,rad*1.63,rad*1.63);
                dc.DrawEllipse(new SolidColorBrush(a),new Pen(airy,w*.0015),center,rad,rad);
                var edge=new SolidColorBrush(Color.FromArgb(151,b.R,b.G,b.B));
                dc.DrawEllipse(edge,null,new Point(center.X+rad*.95,center.Y-rad*.29),rad*.09,rad*.09);
            }else if(family==2){
                for(int j=0;j<9;j++){
                    var geom=new StreamGeometry();double shift=(j-4)*w*.056;
                    using(var path=geom.Open()){
                        path.BeginFigure(new Point(center.X-w*.31+shift,h),true,true);
                        path.LineTo(new Point(center.X+shift,h*(.12+j*.026)),true,false);
                        path.LineTo(new Point(center.X+w*.25+shift,h),true,false);
                    }
                    geom.Freeze();dc.DrawGeometry(j%2==0?airy:shade,new Pen(airy,w*.0007),geom);
                }
            }else if(family==3){
                var random=new Random(8019+variant);
                for(int j=0;j<70;j++){
                    var point=new Point(random.NextDouble()*w,random.NextDouble()*h);
                    double radius=w*(.00035+random.NextDouble()*.00072);
                    dc.DrawEllipse(j%4==0?spark:airy,null,point,radius,radius);
                }
                var constellation=new Point[8];
                for(int j=0;j<constellation.Length;j++){
                    double angle=(j*.81+variant*.17),r=h*(.115+j*.017);
                    constellation[j]=new Point(center.X+Math.Cos(angle)*r*1.37,center.Y+Math.Sin(angle)*r);
                    if(j>0)dc.DrawLine(new Pen(airy,w*.00105),constellation[j-1],constellation[j]);
                    dc.DrawEllipse(spark,null,constellation[j],w*.002,w*.002);
                }
            }else if(family==4){
                for(int j=0;j<12;j++){
                    double radius=h*(.09+j*.043);
                    dc.PushTransform(new RotateTransform(-31+variant*9,center.X,center.Y));
                    dc.DrawEllipse(null,new Pen(j%3==0?spark:airy,w*.00075),
                        new Point(center.X+Math.Sin(j*.4)*h*.05,center.Y-j*h*.012),radius*1.64,radius);
                    dc.Pop();
                }
            }else if(family==5){
                dc.PushTransform(new RotateTransform(-37+variant*12,center.X,center.Y));
                for(int j=-7;j<=7;j++){
                    double x=center.X+j*w*.052;
                    dc.DrawLine(new Pen(j%4==0?spark:airy,w*(j%4==0?.0015:.00065)),new Point(x,-h*.35),new Point(x,h*1.35));
                }
                dc.Pop();
            }else{
                for(int j=0;j<10;j++){
                    var geom=new StreamGeometry();double y=h*(.30+j*.077),height=h*(.16+variant*.033);
                    using(var path=geom.Open()){
                        path.BeginFigure(new Point(0,y+h*.09),false,false);
                        path.BezierTo(new Point(w*.27,y-height),new Point(w*.54,y+height),new Point(w,y-height*.4),true,false);
                    }
                    geom.Freeze();dc.DrawGeometry(null,new Pen(j%3==0?spark:airy,w*(j%3==0?.00135:.00085)),geom);
                }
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
    static string SlotWallIndexPath(bool downloads){return Path.Combine(folder,downloads?"wallpaper-downloads-v1.json":"wallpaper-favorites-v1.json");}
    static Dictionary<string,SlotWallItem> ReadSlotWallFavorites(bool downloads=false){
        var items=new Dictionary<string,SlotWallItem>(StringComparer.Ordinal);
        if(IsDesignPreview||IsDesignSelfTest)return items;
        try{
            var path=SlotWallIndexPath(downloads);
            if(!DesktopWallpaperSource.NoReparsePoints(path)||!File.Exists(path)||new FileInfo(path).Length>256*1024)return items;
            var saved=new JavaScriptSerializer{MaxJsonLength=256*1024}.Deserialize<SlotWallItem[]>(File.ReadAllText(path));
            var native=SlotWallLocal();
            if(saved!=null)foreach(var x in saved.Take(downloads?160:64)){
                if(x==null||x.Key==null)continue;
                if(downloads){
                    if(x.PageId>0&&x.Key=="commons:"+x.PageId&&SlotWallUri(x.Page,"commons.wikimedia.org","/wiki/File:")!=null&&
                        SlotWallCommonsThumb(x.Thumb)!=null&&SlotWallGoodSize(x.Width,x.Height)&&DesktopWallpaperInstall.CatalogWallpaperDownloaded(x.PageId,CatalogWallpaperDigest(x)))
                        items[x.Key+":"+CatalogWallpaperDigest(x)]=x;
                    continue;
                }
                if(x.OpenverseId!=null){
                    if(x.Key=="openverse:"+x.OpenverseId&&SlotOpenverseThumb(x.OpenverseId)!=null&&SlotWallSourcePage(x)!=null&&
                        SlotWallGoodSize(x.Width,x.Height)&&SlotWallUri(x.LicenseUrl,"creativecommons.org","/")!=null)items[x.Key]=x;
                    continue;
                }
                var museum=SlotMuseumSelection().FirstOrDefault(i=>i.Key==x.Key);
                if(museum!=null){items[museum.Key]=museum;continue;}
                if(x.PageId>0&&x.Key=="commons:"+x.PageId&&SlotWallUri(x.Page,"commons.wikimedia.org","/wiki/File:")!=null&&
                    SlotWallCommonsThumb(x.Thumb)!=null&&SlotWallGoodSize(x.Width,x.Height))items[x.Key]=x;
                else{
                    var id=SlotWallNativeId(x.Key);
                    if(id!=0)items[x.Key]=native[id-1];
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
        return items;
    }
    static void WriteSlotWallFavorites(Dictionary<string,SlotWallItem> items,bool downloads=false){
        if(IsDesignPreview||IsDesignSelfTest)return;
        var file=SlotWallIndexPath(downloads);var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            var parent=Path.GetDirectoryName(folder);
            if(parent==null||!DesktopWallpaperSource.NoReparsePoints(parent))return;
            Directory.CreateDirectory(folder);
            if(!DesktopWallpaperSource.NoReparsePoints(folder)||(File.Exists(file)&&!DesktopWallpaperSource.NoReparsePoints(file)))return;
            var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(items.Values.Take(downloads?160:64).ToArray()));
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
    static bool SlotWallExactWide(int width,int height){return Math.Abs((long)width*9-(long)height*16)<=16;}
    static Int32Rect SlotWallCropBounds(int width,int height){
        int unit=Math.Min(width/16,height/9);
        if(unit<=0)return Int32Rect.Empty;
        int targetW=unit*16,targetH=unit*9;
        return new Int32Rect((width-targetW)/2,(height-targetH)/2,targetW,targetH);
    }
    static string CatalogWallpaperDigest(SlotWallItem item){
        if(!item.CatalogCropWide||String.IsNullOrEmpty(item.Sha))return item.Sha;
        return SlotWallSha(Encoding.ASCII.GetBytes("slot-crop-v1:"+item.Sha.ToLowerInvariant()),true);
    }
    static SlotWallItem CatalogCropVariant(SlotWallItem item,bool crop){
        if(!crop||item.PageId<=0||SlotWallExactWide(item.Width,item.Height))return item;
        return new SlotWallItem{Key=item.Key,Title=item.Title,Artist=item.Artist,License=item.License,LicenseUrl=item.LicenseUrl,
            Page=item.Page,Original=item.Original,Thumb=item.Thumb,Sha=item.Sha,Color=item.Color,PageId=item.PageId,
            Width=item.Width,Height=item.Height,CatalogCropWide=true};
    }
    static BitmapSource CatalogCropImage(BitmapSource image){
        var box=SlotWallCropBounds(image.PixelWidth,image.PixelHeight);
        if(box.IsEmpty||box.Width==image.PixelWidth&&box.Height==image.PixelHeight)return image;
        var crop=new CroppedBitmap(image,box);crop.Freeze();return crop;
    }
    static bool SlotWallMatches(SlotWallItem i,int resolution,int aspect,int license,string color){
        if(i.Width<=0||i.Height<=0)return false;
        double ratio=(double)i.Width/i.Height;
        if(aspect==1&&(ratio<1.28||ratio>2.45)||aspect==2&&ratio<2.10||aspect==3&&ratio>=1||
            aspect==4&&(ratio<.90||ratio>1.10)||aspect==5&&ratio<=1.10||aspect==6&&!SlotWallExactWide(i.Width,i.Height))return false;
        int shortEdge=Math.Min(i.Width,i.Height);
        if(aspect==1&&!SlotWallExactWide(i.Width,i.Height))shortEdge=SlotWallCropBounds(i.Width,i.Height).Height;
        if(resolution>0&&shortEdge<SlotWallResolution[resolution])return false;
        if(license==1&&i.Local==0&&!i.License.StartsWith("CC0",StringComparison.OrdinalIgnoreCase)&&!i.License.Equals("Public domain",StringComparison.OrdinalIgnoreCase))return false;
        if(license==2&&!i.License.StartsWith("CC BY",StringComparison.OrdinalIgnoreCase))return false;
        return color==null||i.Color==null||i.Color==color;
    }
    static int CountVisibleSlotWallResults(IEnumerable<SlotWallGridItem> rows){
        // IsVisible also reflects whether WPF has loaded the tab; here only filtering matters.
        return rows.Count(row=>row.Card.Visibility==Visibility.Visible);
    }
    FrameworkElement BuildSlot12WallpaperCatalog(bool favoritesOnly,bool downloadsOnly){
        var page=new DockPanel{Name="SlotOnlineWallpaperCatalog",Margin=new Thickness(10)};
        var head=new StackPanel{Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(head,Dock.Top);page.Children.Add(head);
        bool localSection=favoritesOnly||downloadsOnly;
        var heading=StudioTitle(downloadsOnly?L("Скачанные обои","Downloaded wallpapers"):
            favoritesOnly?L("Избранные обои","Favorite wallpapers"):L("Обои на любую тему","Wallpapers for every mood"),34);
        heading.Name="WallpaperHeroTitle";head.Children.Add(heading);
        var intro=GuideText(downloadsOnly?L("Обои, которые Slot хранит локально.","Wallpapers stored locally by Slot."):
            favoritesOnly?L("Обои, которые ты сохранил.","Wallpapers you have saved."):
            L("Найди фон для рабочего стола и выбери нужное разрешение.","Find a desktop background at the resolution you want."),14,StudioMuted);
        intro.Margin=new Thickness(0,6,0,12);head.Children.Add(intro);
        var searchRow=new DockPanel{Margin=new Thickness(0,7,0,4),LastChildFill=true};head.Children.Add(searchRow);
        var searchActions=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(searchActions,Dock.Right);searchRow.Children.Add(searchActions);
        var details=new StackPanel{Visibility=Visibility.Collapsed};head.Children.Add(details);
        var filters=new WrapPanel{Margin=new Thickness(0,1,0,4)};details.Children.Add(filters);
        var targetMonitor=StaticWallpaperMonitorPicker("SlotOnlineWallpaperMonitor");
        filters.Children.Add(targetMonitor);
        var input=new TextBox{Name="WallpaperCatalogSearch",MinWidth=185,MaxLength=150,MinHeight=34,Margin=new Thickness(0,0,7,0),
            VerticalContentAlignment=VerticalAlignment.Center,ToolTip=L("Например: зимний вайб, ночь в Токио, машины","For example: winter vibes, Tokyo at night, cars")};
        var searchShell=new Grid();
        var watermark=Label(L("Зимний вайб, ночь в Токио, машины…","Winter vibes, Tokyo at night, cars…"),13,StudioMuted);
        watermark.TextTrimming=TextTrimming.CharacterEllipsis;
        watermark.Margin=new Thickness(12,0,10,0);watermark.VerticalAlignment=VerticalAlignment.Center;watermark.IsHitTestVisible=false;
        searchShell.Children.Add(input);searchShell.Children.Add(watermark);searchRow.Children.Add(searchShell);
        System.Windows.Automation.AutomationProperties.SetName(input,L("Поиск обоев","Search wallpapers"));
        bool wideSearch=!localSection;var webMenu=new ContextMenu{Background=StudioPanel,Foreground=StudioText,BorderBrush=StudioEdge,BorderThickness=new Thickness(1),Padding=new Thickness(6)};
        var elsewhere=StudioButton(L("Другие сайты ↗","Other sites ↗"),()=>{});elsewhere.Name="WallpaperWebSources";elsewhere.IsEnabled=false;
        elsewhere.ToolTip=L("Откроет запрос в браузере. Точные пропорции проверяются только внутри Slot.","Opens the query in your browser. Only in-app results can be checked for an exact aspect ratio.");
        elsewhere.ContextMenu=webMenu;
        elsewhere.Click+=(s,e)=>{webMenu.PlacementTarget=elsewhere;webMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;webMenu.IsOpen=true;};
        elsewhere.Visibility=ShowIf(!localSection);searchActions.Children.Add(elsewhere);
        foreach(var provider in new[]{"Pinterest","Openverse","Unsplash","Flickr"}){
            string site=provider;
            var link=new MenuItem{Header=site+" ↗",Name="WallpaperSearch"+site,Foreground=StudioText};
            link.Click+=(s,e)=>{
                var url=SlotWallExternalSearch(site,input.Text,wideSearch);
                if(url!=null&&!IsDesignPreview&&!IsDesignSelfTest)OpenDeskLink(url.AbsoluteUri);
            };
            webMenu.Items.Add(link);
        }
        input.TextChanged+=(s,e)=>{
            watermark.Visibility=ShowIf(input.Text.Length==0);
            bool hasQuery=SlotWallTokens(input.Text).Length>0;
            elsewhere.IsEnabled=hasQuery;
        };
        Func<string[],ComboBox> select=values=>{var box=new ComboBox{ItemsSource=values,SelectedIndex=0,MinHeight=32,Margin=new Thickness(0,0,5,0)};filters.Children.Add(box);return box;};
        var resolution=select(new[]{L("Любое качество","Any resolution"),"1080p+","1440p+","4K+"});resolution.Name="WallpaperCatalogQuality";
        var aspect=select(new[]{L("Любые пропорции","Any aspect ratio"),L("Под экран 16:9","Fit to 16:9"),L("Широкие (2.1:1+)","Ultrawide (2.1:1+)"),L("Вертикальные","Portrait"),L("Квадратные","Square"),L("Альбомные","Landscape"),L("Только исходные 16:9","Native 16:9 only")});aspect.Name="WallpaperCatalogAspect";aspect.SelectedIndex=localSection?0:1;
        var license=select(new[]{L("Любая открытая лицензия","Any open license"),L("CC0 / общественное достояние","CC0 / public domain"),"CC BY / BY-SA"});
        var color=select(new[]{L("Любой цвет","Any color"),L("Тёмные","Dark"),L("Тёплые","Warm"),L("Холодные","Cool"),L("Зелёные","Green"),L("Нейтральные","Neutral")});
        var sort=select(new[]{L("По совпадению","Most relevant"),L("Сначала крупнее","Largest first")});
        string[] colors={null,"dark","warm","cool","green","neutral"};
        var statusLine=new DockPanel{Margin=new Thickness(0,3,0,3)};head.Children.Add(statusLine);
        var visibleCount=GuideText("",12,StudioMuted);visibleCount.Name="WallpaperVisibleCount";
        visibleCount.Visibility=Visibility.Collapsed;DockPanel.SetDock(visibleCount,Dock.Right);statusLine.Children.Add(visibleCount);
        var status=GuideText("",12,StudioMuted);statusLine.Children.Add(status);
        var tiles=new WrapPanel{Name="WallpaperResultCards"};var resultFlow=new StackPanel{Name="WallpaperResultsFlow"};resultFlow.Children.Add(tiles);
        var scroll=new ScrollViewer{Content=resultFlow,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var results=new Grid();results.Children.Add(scroll);page.Children.Add(results);
        var emptyBody=new StackPanel{Margin=new Thickness(20),MaxWidth=440};
        var emptyTitle=StudioTitle("",21);emptyBody.Children.Add(emptyTitle);
        var emptyHint=GuideText("",13,StudioMuted);emptyHint.Margin=new Thickness(0,6,0,0);emptyBody.Children.Add(emptyHint);
        var emptyCard=StudioCard(emptyBody,0);emptyCard.Name="WallpaperSearchEmpty";emptyCard.HorizontalAlignment=HorizontalAlignment.Center;emptyCard.VerticalAlignment=VerticalAlignment.Center;
        emptyCard.IsHitTestVisible=false;results.Children.Add(emptyCard);
        Action<string,string> showEmpty=(title,detail)=>{emptyTitle.Text=title;emptyHint.Text=detail;emptyCard.Visibility=ShowIf(!String.IsNullOrEmpty(title));};
        var favorites=ReadSlotWallFavorites();var downloads=ReadSlotWallFavorites(true);var activeFiles=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var rows=new List<SlotWallGridItem>();var items=new List<SlotWallItem>();
        var previews=new SemaphoreSlim(2);var seen=new HashSet<string>(StringComparer.Ordinal);CancellationTokenSource current=new CancellationTokenSource();
        var thumbnailHistory=new Queue<SlotWallItem>();
        var pendingThumbs=new HashSet<SlotWallItem>();
        string next=null,last=null;bool applying=false,searching=false;
        int otherPage=1;bool moreExternal=false;


        var seenPages=new HashSet<int>();
        Action paint=null,loadVisible=null;Func<bool,Task> run=null;

        Action startSearch=()=>{if(!searching){var task=run(false);GC.KeepAlive(task);}};
        var search=StudioButton(L("Найти","Search"),startSearch,true);search.Name="WallpaperSearchInSlot";
        search.ToolTip=L("Поиск по Wikimedia Commons и Openverse внутри Slot.","Search Wikimedia Commons and Openverse in Slot.");
        searchActions.Children.Insert(0,search);
        var filterToggle=StudioButton(L("Фильтры","Filters"),()=>{});filterToggle.Name="WallpaperCatalogFilters";
        filterToggle.Click+=(s,e)=>{
            bool opened=details.Visibility!=Visibility.Visible;
            details.Visibility=ShowIf(opened);filterToggle.Background=opened?StudioSelected:StudioPanel;
            System.Windows.Automation.AutomationProperties.SetItemStatus(filterToggle,opened?L("Открыты","Expanded"):L("Свёрнуты","Collapsed"));
        };searchActions.Children.Insert(1,filterToggle);
        var more=StudioButton(L("Ещё обои","More wallpapers"),()=>{var task=run(true);GC.KeepAlive(task);});
        more.Name="WallpaperMoreAtEnd";more.IsEnabled=false;more.Visibility=Visibility.Collapsed;
        more.HorizontalAlignment=HorizontalAlignment.Center;more.Margin=new Thickness(0,8,0,12);resultFlow.Children.Add(more);
        Action syncResultState=()=>{
            int visible=CountVisibleSlotWallResults(rows);
            int total=localSection?(downloadsOnly?downloads.Count:favorites.Count):items.Count;
            visibleCount.Visibility=ShowIf(total>0);
            visibleCount.Text=total==0?"":L("Показано: ","Showing: ")+visible+L(" из "," of ")+total;
            if(visible>0||searching){showEmpty("","");return;}
            if(total>0){
                showEmpty(L("Ничего не подходит","No matching wallpapers"),
                    more.IsEnabled?L("Сними фильтр или нажми «Ещё обои».","Clear a filter or click More wallpapers."):
                    L("Сними фильтр или измени запрос.","Clear a filter or change your search."));
            }else if(downloadsOnly)showEmpty(L("Пока ничего не скачано","No downloads yet"),L("Нажми «Скачать» или «Применить» на обоях Wikimedia.","Click Download or Apply on a Wikimedia wallpaper."));
            else if(favoritesOnly)showEmpty(L("Избранное пока пусто","No favorites found"),L("Сохраняй понравившиеся обои сердечком в результатах поиска.","Save wallpapers with the heart button in search results."));
            else if(SlotWallQueryText(input.Text).Length==0)showEmpty(L("Что ищем?","What are you looking for?"),L("Попробуй «зимний вайб», «ночь в Токио» или напиши свою тему.","Try “winter vibes”, “Tokyo at night”, or type any topic."));
            else showEmpty(L("Обои не найдены","No wallpapers found"),more.IsEnabled?
                L("Попробуй «Ещё обои» или измени запрос.","Try More wallpapers or change your search."):
                L("Попробуй расширить запрос или поискать на другом сайте.","Try a broader query or another site."));
        };
        var loading=new ProgressBar{Name="WallpaperLoading",IsIndeterminate=true,Height=3,Foreground=StudioMint,Background=StudioEdge,
            Visibility=Visibility.Collapsed,Margin=new Thickness(0,1,0,5)};
        head.Children.Add(loading);
        Func<Task> loadActive=async ()=>{
            if(IsDesignSelfTest||IsDesignPreview)return;
            var files=await DesktopWallpaperInstall.CatalogActiveWallpaperFilesAsync();
            activeFiles=new HashSet<string>(files??new string[0],StringComparer.OrdinalIgnoreCase);
        };
        Func<SlotWallItem,bool> isActive=item=>item.PageId>0&&activeFiles.Contains(DesktopWallpaperInstall.CatalogWallpaperPath(item.PageId,CatalogWallpaperDigest(item)));
        Func<SlotWallItem,bool> isSaved=item=>item.PageId>0&&DesktopWallpaperInstall.CatalogWallpaperDownloaded(item.PageId,CatalogWallpaperDigest(item));
        Action<SlotWallItem> rememberDownload=item=>{
            string key=item.Key+":"+CatalogWallpaperDigest(item);
            downloads.Remove(key);downloads[key]=item;
            WriteSlotWallFavorites(downloads,true);
        };
        Func<SlotWallItem,CancellationToken,Task<BitmapSource>> resolve=async (item,token)=>{
            if(item.Local>0)return SlotWallLocalBitmap(item.Local,true);
            if(item.Museum>0)return await SlotMuseumVerifyApply(item,token);
            var data=await SlotWallGet("pageids="+item.PageId.ToString(CultureInfo.InvariantCulture),token);
            var fresh=data!=null&&data.query!=null&&data.query.pages!=null?ReadSlotWallPage(data.query.pages.FirstOrDefault()):null;
            if(fresh==null||fresh.PageId!=item.PageId||fresh.License!=item.License||fresh.Artist!=item.Artist||fresh.Sha!=item.Sha)
                throw new IOException("Wallpaper metadata changed.");
            var raw=await SlotWallDownload(SlotWallUri(fresh.Original,"upload.wikimedia.org","/wikipedia/commons/"),SlotWallImageCap,token);
            if(!String.Equals(SlotWallSha(raw,fresh.Sha.Length==40),fresh.Sha,StringComparison.OrdinalIgnoreCase))throw new IOException("Wallpaper hash mismatch.");
            return await Task.Run(()=>DecodeSlotWall(raw,7680,fresh.Width,fresh.Height),token);
        };
        Func<SlotWallItem,bool,Task> saveOrApply=async (item,apply)=>{
            var digest=CatalogWallpaperDigest(item);
            if(IsDesignPreview||IsDesignSelfTest||fullscreenPaused||applying)return;
            string monitorId=SelectedStaticWallpaperMonitor(targetMonitor);
            applying=true;status.Text=apply?L("Подготавливаю обои…","Preparing wallpaper…"):L("Скачиваю обои…","Downloading wallpaper…");
            using(var token=new CancellationTokenSource(TimeSpan.FromSeconds(40))){
                try{
                    if(item.PageId>0){
                        if(!isSaved(item)){
                            var image=await resolve(item,token.Token);
                            if(image==null||fullscreenPaused)throw new IOException("Wallpaper unavailable.");
                                                        if(item.CatalogCropWide)image=CatalogCropImage(image);
                            var saved=await DesktopWallpaperInstall.SaveCatalogWallpaperAsync(item.PageId,digest,image);
                            if(!saved.Success)throw new IOException("Wallpaper could not be cached.");
                        }
                        rememberDownload(item);
                        if(apply&&!fullscreenPaused){
                            var result=await DesktopWallpaperInstall.ApplyCatalogWallpaperAsync(item.PageId,digest,monitorId);
                            RememberSlotWallpaperResult(result,null,item.Title);status.Text=WallpaperInstallMessage(result,false);
                        }else status.Text=L("Сохранено в «Скачанных».","Saved in Downloads.");
                    }else if(apply){
                        var image=await resolve(item,token.Token);
                        if(image==null||fullscreenPaused)throw new IOException("Wallpaper unavailable.");
                        var result=await DesktopWallpaperInstall.ApplyBitmapAsync(image,monitorId);
                        RememberSlotWallpaperResult(result,null,item.Title);status.Text=WallpaperInstallMessage(result,false);
                    }
                }catch(Exception e){
                    if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;
                    status.Text=L("Не удалось сохранить или применить обои. Проверь источник и место на диске.","Could not save or apply this wallpaper. Check the source and available disk space.");
                }finally{applying=false;}
                await loadActive();paint();
            }
        };
        Func<SlotWallItem,bool,Task> turnOffOrDelete=async (item,remove)=>{
            if(IsDesignPreview||IsDesignSelfTest||fullscreenPaused||applying||item.PageId<=0)return;
            if(remove&&MessageBox.Show(this,L("Удалить только скачанную копию обоев из Slot? Личные файлы не затрагиваются.",
                "Delete only the Slot download? Personal files are not affected."),L("Удалить обои?","Delete wallpaper?"),
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            applying=true;
            try{
                if(remove){
                    var result=await DesktopWallpaperInstall.DeleteCatalogWallpaperAsync(item.PageId,CatalogWallpaperDigest(item));
                    if(result.Success){
                        downloads.Remove(item.Key+":"+CatalogWallpaperDigest(item));WriteSlotWallFavorites(downloads,true);
                        if(downloadsOnly)items.RemoveAll(x=>x.Key==item.Key&&CatalogWallpaperDigest(x)==CatalogWallpaperDigest(item));
                        status.Text=L("Скачанная копия удалена.","Downloaded copy deleted.");
                    }else status.Text=L("Не удалось удалить копию. Сначала выключи её на рабочем столе.","Could not delete the copy. Turn it off on the desktop first.");
                }else{
                    var result=await DesktopWallpaperInstall.TurnOffCatalogWallpaperAsync(item.PageId,CatalogWallpaperDigest(item));
                    status.Text=result.Success?L("Обои выключены. Скачанная копия осталась.","Wallpaper turned off. The download was kept."):
                        L("Не удалось выключить обои на всех экранах.","Could not turn off the wallpaper on every display.");
                }
            }finally{applying=false;}
                await loadActive();paint();
        };
        Func<SlotWallGridItem,CancellationToken,Task> preview=async (row,token)=>{
            // The download/apply variant can change on each repaint. The preview belongs to the source result.
            var source=row.PreviewItem;
            if(IsDesignPreview||IsDesignSelfTest||fullscreenPaused||row.Started||!pendingThumbs.Add(source))return;
            row.Started=true;
            bool acquired=false;
            try{
                await previews.WaitAsync(token);acquired=true;
                token.ThrowIfCancellationRequested();
                Tuple<BitmapSource,string> decoded;
                if(downloadsOnly){
                    // Saved wallpapers must remain browsable without network access.
                    decoded=await Task.Run(()=>ReadDownloadedSlotWallThumbnail(source,token),token);
                }else{
                    var data=await SlotWallDownload(SlotWallThumbnail(source),SlotWallThumbCap,token);
                    token.ThrowIfCancellationRequested();
                    decoded=await Task.Run(()=>DecodeSlotWallThumbnail(data,token),token);
                }
                token.ThrowIfCancellationRequested();
                if(decoded==null)return;
                source.Color=decoded.Item2;source.Display=decoded.Item1;
                foreach(var currentRow in rows.Where(x=>ReferenceEquals(x.PreviewItem,source))){
                    currentRow.BindPreview();
                    currentRow.Card.Visibility=SlotWallMatches(source,resolution.SelectedIndex,aspect.SelectedIndex,license.SelectedIndex,colors[Math.Max(0,color.SelectedIndex)])?Visibility.Visible:Visibility.Collapsed;
                }
                syncResultState();
                thumbnailHistory.Enqueue(source);
                while(thumbnailHistory.Count>SlotWallCachedPreviews){
                    var old=thumbnailHistory.Dequeue();
                    old.Display=null;
                    foreach(var oldRow in rows.Where(x=>ReferenceEquals(x.PreviewItem,old)))oldRow.BindPreview();
                }
            }catch(Exception e){if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;}
            finally{pendingThumbs.Remove(source);if(acquired)previews.Release();}
        };
        loadVisible=()=>{
            if(!scroll.IsLoaded||scroll.ActualHeight<1||fullscreenPaused)return;
            foreach(var row in rows.Where(row=>row.PreviewItem.Local==0&&!row.Started&&row.Card.IsVisible)){
                try{
                    var rect=row.Card.TransformToAncestor(scroll).TransformBounds(new Rect(0,0,row.Card.ActualWidth,row.Card.ActualHeight));
                    if(rect.Bottom>=-100&&rect.Top<=scroll.ActualHeight+130){var task=preview(row,current.Token);GC.KeepAlive(task);}
                }catch(InvalidOperationException){}
            }
        };
        paint=()=>{
            tiles.Children.Clear();rows.Clear();
            var filtered=items.Where(i=>SlotWallMatches(i,Math.Max(0,resolution.SelectedIndex),Math.Max(0,aspect.SelectedIndex),Math.Max(0,license.SelectedIndex),colors[Math.Max(0,color.SelectedIndex)]));
            if(sort.SelectedIndex==1)filtered=filtered.OrderByDescending(item=>(long)item.Width*item.Height);
            foreach(var entry in filtered){
                var item=CatalogCropVariant(entry,!localSection&&aspect.SelectedIndex==1);
                var body=new StackPanel();var picture=new Grid{Height=132,Background=StudioRail,ClipToBounds=true};
                var img=new Image{Stretch=Stretch.UniformToFill};var alt=GuideText(L("Превью","Preview"),12,StudioMuted);
                alt.HorizontalAlignment=HorizontalAlignment.Center;alt.VerticalAlignment=VerticalAlignment.Center;
                if(entry.Local>0&&entry.Display==null)entry.Display=SlotWallLocalBitmap(entry.Local,false);
                picture.Children.Add(img);picture.Children.Add(alt);body.Children.Add(picture);
                var title=StudioTitle(item.Title,14);title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;title.ToolTip=item.Title;body.Children.Add(title);
                var crop=item.CatalogCropWide?SlotWallCropBounds(item.Width,item.Height):Int32Rect.Empty;
                var sizeLabel=(crop.IsEmpty?item.Width+" × "+item.Height:crop.Width+" × "+crop.Height+L(" · кадрирование"," · cropped"));
                var author=GuideText(item.Artist+" · "+sizeLabel+" · "+item.License,10,StudioMuted);author.Height=34;body.Children.Add(author);
                var buttons=new WrapPanel();body.Children.Add(buttons);
                if(item.OpenverseId==null){
                    bool active=isActive(item),cached=isSaved(item);
                    var choose=StudioButton(active?L("Выключить","Turn off"):L("Применить","Apply"),()=>{
                        var task=active?turnOffOrDelete(item,false):saveOrApply(item,true);GC.KeepAlive(task);
                    });
                    choose.Name=active?"WallpaperTurnOffResult":"WallpaperApplyResult";choose.IsEnabled=!IsDesignPreview&&!IsDesignSelfTest;buttons.Children.Add(choose);
                    if(item.PageId>0){
                        var secondary=StudioButton(cached?L("Удалить","Delete"):L("Скачать","Download"),()=>{
                            var task=cached?turnOffOrDelete(item,true):saveOrApply(item,false);GC.KeepAlive(task);
                        });
                        secondary.Name=cached?"WallpaperDeleteResult":"WallpaperDownloadResult";
                        secondary.ToolTip=cached?L("Удалить локальную копию Slot","Delete Slot’s local copy"):L("Сохранить в раздел «Скачанные»","Save to Downloads in Slot");
                        secondary.IsEnabled=!IsDesignPreview&&!IsDesignSelfTest&&!active;buttons.Children.Add(secondary);
                    }
                }else{
                    var openSite=StudioButton(L("Скачать у источника ↗","Download at source ↗"),()=>{
                        var url=SlotWallSourcePage(item);
                        if(url!=null&&!IsDesignSelfTest&&!IsDesignPreview)OpenDeskLink(url.AbsoluteUri);
                    });
                    openSite.ToolTip=L("Размер указан источником. Скачай оригинал на сайте и добавь его в «Мои обои».",
                        "The source reports the size. Download the original there and import it into My wallpapers.");
                    buttons.Children.Add(openSite);
                }
                var fav=StudioButton(favorites.ContainsKey(item.Key)?"♥":"♡",()=>{});fav.Name="WallpaperFavoriteResult";
                fav.ToolTip=L("Избранное","Favorites");fav.Click+=(s,e)=>{
                    if(favorites.ContainsKey(item.Key)){favorites.Remove(item.Key);fav.Content="♡";}
                    else if(favorites.Count<64){favorites[item.Key]=item;fav.Content="♥";}
                    WriteSlotWallFavorites(favorites);
                    if(favoritesOnly){var task=run(false);GC.KeepAlive(task);}
                };buttons.Children.Add(fav);
                var article=SlotWallSourcePage(item);
                var rights=SlotWallUri(item.LicenseUrl,"creativecommons.org","/");
                var card=StudioCard(body,9);card.Width=252;card.Margin=new Thickness(0,0,9,9);tiles.Children.Add(card);
                if(article!=null){
                    var credits=new ContextMenu{Background=StudioPanel,Foreground=StudioText,BorderBrush=StudioEdge};
                    var originalLink=new MenuItem{Header=L("Открыть источник","Open source"),Foreground=StudioText};
                    originalLink.Click+=(s,e)=>{if(!IsDesignPreview&&!IsDesignSelfTest)OpenDeskLink(article.AbsoluteUri);};credits.Items.Add(originalLink);
                    if(rights!=null){
                        var licenseLink=new MenuItem{Header=L("Открыть лицензию","Open license"),Foreground=StudioText};
                        licenseLink.Click+=(s,e)=>{if(!IsDesignPreview&&!IsDesignSelfTest)OpenDeskLink(rights.AbsoluteUri);};credits.Items.Add(licenseLink);
                    }
                    card.ContextMenu=credits;author.ToolTip=L("Источник и лицензия: правый клик по карточке.","Source and license: right-click the card.");
                }
                var row=new SlotWallGridItem{PreviewItem=entry,Card=card,Image=img,Alt=alt};row.BindPreview();rows.Add(row);
                card.Loaded+=(s,e)=>loadVisible();
            }
            syncResultState();
        };
        run=async append=>{
            if(searching||fullscreenPaused)return;
            var query=SlotWallQueryText(input.Text);
            int size=Math.Max(0,resolution.SelectedIndex);
            var signature=query+"|"+size.ToString(CultureInfo.InvariantCulture);
            if(append&&((next==null&&!moreExternal)||last!=signature))return;
            if(!append){
                current.Cancel();current.Dispose();current=new CancellationTokenSource();
                next=null;otherPage=1;moreExternal=true;seen.Clear();seenPages.Clear();items.Clear();scroll.ScrollToTop();
                more.Visibility=Visibility.Collapsed;more.IsEnabled=false;
            }
            if(localSection){
                var tokens=SlotWallTokens(input.Text);
                items=(downloadsOnly?downloads:favorites).Values.Where(i=>tokens.All(t=>(i.Title+" "+i.Artist).IndexOf(t,StringComparison.CurrentCultureIgnoreCase)>=0)).ToList();
                paint();return;
            }
            if(query.Length==0){status.Text="";paint();return;}
            if(IsDesignPreview||IsDesignSelfTest){status.Text=L("Поиск по сети не запускается в режиме предпросмотра.","Online search does not run in preview mode.");paint();return;}
            var token=current.Token;
            last=signature;searching=true;input.IsReadOnly=true;
            resolution.IsEnabled=search.IsEnabled=more.IsEnabled=false;
            if(!append){tiles.Children.Clear();rows.Clear();syncResultState();}
            status.Text=L("Ищу обои…","Searching for wallpapers…");loading.Visibility=Visibility.Visible;
            var external=(moreExternal&&items.Count<SlotWallMaxResults)?SearchSlotOpenverse(query,size,otherPage,token):null;
            bool failedCommons=false,failedExternal=false;
            try{
                int offset=append&&next!=null?Int32.Parse(next,CultureInfo.InvariantCulture):0;
                int before=items.Count(x=>SlotWallMatches(x,size,aspect.SelectedIndex,0,null));
                for(int batch=0;(!append||next!=null)&&batch<SlotWallPagesPerAction;batch++){
                    var reply=await SlotWallGet(SlotWallSearchRequest(query,size,offset),token);
                    if(token.IsCancellationRequested)break;
                    var result=reply!=null&&reply.query!=null?reply.query.pages:null;
                    if(result!=null)foreach(var resultPage in result.Where(x=>x!=null).OrderBy(x=>x.index)){
                        var found=ReadSlotWallPage(resultPage);
                        if(found!=null&&items.Count<SlotWallMaxResults&&!seenPages.Contains(found.PageId)&&seen.Add(found.Sha)){
                            seenPages.Add(found.PageId);items.Add(found);
                        }
                    }
                    next=items.Count<SlotWallMaxResults?SlotWallNext(reply,offset):null;
                    if(!append&&batch==0&&items.Any(x=>SlotWallMatches(x,size,aspect.SelectedIndex,0,null))){
                        paint();status.Text=L("Показываю первые результаты…","Showing the first results…");
                    }
                    if(next==null||items.Count(x=>SlotWallMatches(x,size,aspect.SelectedIndex,0,null))-before>=10)break;
                    offset=Int32.Parse(next,CultureInfo.InvariantCulture);
                }
            }catch(Exception e){
                if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;
                failedCommons=true;
            }
            try{
                if(external!=null){
                    var reply=await external;
                    if(!token.IsCancellationRequested&&reply!=null&&reply.results!=null){
                        foreach(var record in reply.results){
                            var found=ReadSlotOpenverseRecord(record);
                            if(found!=null&&items.Count<SlotWallMaxResults&&seen.Add(found.Page))items.Add(found);
                        }
                        moreExternal=otherPage<12&&!String.IsNullOrWhiteSpace(reply.next);
                        otherPage++;
                    }else moreExternal=false;
                }
                if(token.IsCancellationRequested)return;
            }catch(Exception e){
                if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;
                failedExternal=true;moreExternal=false;
                if(token.IsCancellationRequested)return;
            }finally{
                searching=false;input.IsReadOnly=false;resolution.IsEnabled=search.IsEnabled=true;loading.Visibility=Visibility.Collapsed;
                more.IsEnabled=items.Count<SlotWallMaxResults&&(next!=null||moreExternal);more.Visibility=ShowIf(more.IsEnabled);
            }
            paint();
            var unavailable=failedCommons&&failedExternal?L("Источники не ответили.","Sources did not respond."):
                failedCommons?L("Wikimedia не ответила.","Wikimedia did not respond."):
                failedExternal?L("Openverse не ответил.","Openverse did not respond."):"";
            status.Text=unavailable;
        };
        input.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter){startSearch();e.Handled=true;}};
        input.TextChanged+=(s,e)=>{
            more.IsEnabled=(next!=null||moreExternal)&&last==SlotWallQueryText(input.Text)+"|"+Math.Max(0,resolution.SelectedIndex).ToString(CultureInfo.InvariantCulture);
            if(localSection||SlotWallQueryText(input.Text).Length==0)startSearch();
        };
        resolution.SelectionChanged+=(s,e)=>startSearch();
        Action refilter=()=>paint();
        aspect.SelectionChanged+=(s,e)=>{wideSearch=aspect.SelectedIndex==1||aspect.SelectedIndex==6;refilter();};
        foreach(var selector in new[]{license,color,sort})selector.SelectionChanged+=(s,e)=>refilter();
        page.Loaded+=async (s,e)=>{if(!IsDesignSelfTest&&!IsDesignPreview){await loadActive();if(!searching&&!applying)paint();}};
        scroll.ScrollChanged+=(s,e)=>loadVisible();
        page.Unloaded+=(s,e)=>current.Cancel();
        var initial=run(false);GC.KeepAlive(initial);
        return page;
    }
    static void WriteSlotWallpaperDownload(string target,BitmapSource image,CancellationToken token){
        string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            token.ThrowIfCancellationRequested();
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));encoder.Save(output);
            }
            token.ThrowIfCancellationRequested();
            if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    void CheckSlot12WallpaperCatalog(){
        CheckStudio(SlotWallQueryText("Ночь, горы; лес")=="night mountains forest"&&
            SlotWallQueryText("зимний вайб")=="winter snow landscape"&&SlotWallQueryText("нось Токио")=="night Tokyo"&&
            SlotWallQueryText("машины Porsche 911")=="cars porsche 911"&&SlotWallQueryText("山")=="山","Wallpaper queries adapt Russian phrases without dropping arbitrary words");
        var good=new SlotOpenverseRecord{id="53ec13a1-6c5a-4127-8fc4-68a2181951cb",title="Snow",creator="Author",source="stocksnap",
            foreign_landing_url="https://stocksnap.io/photo/winter-XV8R3PQ2TZ",license="cc0",license_url="https://creativecommons.org/publicdomain/zero/1.0/",
            width=6144,height=4069,mature=false};
        var listed=ReadSlotOpenverseRecord(good);
        CheckStudio(listed!=null&&SlotWallThumbnail(listed).Host=="api.openverse.org"&&SlotWallSourcePage(listed).Host=="stocksnap.io"&&
            listed.Original==null&&SlotWallMatches(listed,3,0,1,null),"Openverse source cards use only approved HTTPS destinations and the same resolution filters");
        good.foreign_landing_url="https://stocksnap.io.evil.test/photo/winter-123";
        CheckStudio(ReadSlotOpenverseRecord(good)==null,"Untrusted source URL is rejected");
        CheckStudio(SlotWallMatches(new SlotWallItem{Width=3840,Height=2160},0,1,0,null)&&
            SlotWallMatches(new SlotWallItem{Width=4212,Height=2369},0,1,0,null)&&
            SlotWallMatches(new SlotWallItem{Width=3840,Height=2400},3,1,0,null)&&
            !SlotWallMatches(new SlotWallItem{Width=3840,Height=2400},0,6,0,null)&&
            !SlotWallMatches(new SlotWallItem{Width=1200,Height=1920},0,1,0,null),"The default fits landscape sources to 16:9, with exact-only also available");
        var cropFixture=SlotWallCropBounds(3840,2400);
        CheckStudio(cropFixture.X==0&&cropFixture.Y==120&&cropFixture.Width==3840&&cropFixture.Height==2160,
            "Wallpaper 16:9 crop is centered and never upscales");
        var sourceFixture=new SlotWallItem{PageId=42,Sha=new string('a',40),Width=3840,Height=2400};
        var variant=CatalogCropVariant(sourceFixture,true);
        CheckStudio(variant.CatalogCropWide&&variant.Sha==sourceFixture.Sha&&CatalogWallpaperDigest(variant)!=sourceFixture.Sha&&
            !sourceFixture.CatalogCropWide,"Cropped downloads do not overwrite or replace original downloads");
        CheckStudio(Uri.UnescapeDataString(SlotWallExternalSearch("Pinterest","Токио",true).Query).Contains("16:9 wallpaper"),
            "External search keeps a 16:9 hint without claiming enforcement by other websites");
        var pin=SlotWallExternalSearch("Pinterest","Ночь & Токио #1");
        CheckStudio(pin.Host=="www.pinterest.com"&&pin.AbsolutePath=="/search/pins/"&&
            Uri.UnescapeDataString(pin.Query)=="?q=Ночь & Токио #1"&&pin.Fragment==""&&
            SlotWallExternalSearch("Openverse","зимний вайб").Query=="?q=winter%20snow%20landscape"&&
            SlotWallExternalSearch("Unsplash","ночь в Токио").AbsolutePath=="/s/photos/night-tokyo"&&
            SlotWallExternalSearch("Flickr","машины").Query=="?text=cars"&&
            SlotWallExternalSearch("Pinterest"," &/?")==null&&SlotWallExternalSearch("other","cars")==null,
            "External wallpaper searches use fixed HTTPS sites, escaping and an intentional query");
        CheckStudio(SlotWallUri("https://upload.wikimedia.org.evil.test/wikipedia/commons/x","upload.wikimedia.org","/wikipedia/commons/")==null&&
            SlotWallUri("https://bad@upload.wikimedia.org/wikipedia/commons/x","upload.wikimedia.org","/wikipedia/commons/")==null,"Wallpaper hosts and paths are allowlisted exactly");
        CheckStudio(SlotMuseumSelection().Length==3&&SlotMuseumSelection().All(i=>i.License=="Public domain"&&i.Width>3840&&SlotWallThumbnail(i)!=null&&SlotWallSourcePage(i)!=null&&SlotWallMatches(i,3,0,1,null)),
            "Chicago artworks have curated public-domain records and safe official IIIF links");
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{27,51,221,255},4)));
        byte[] previewBytes;
        using(var stream=new MemoryStream()){encoder.Save(stream);previewBytes=stream.ToArray();}
        var saveFixture=Path.Combine(Path.GetTempPath(),"slot-wallpaper-"+Guid.NewGuid().ToString("N")+".png");
        try{
            var render=DecodeSlotWall(previewBytes,7680,1,1);
            WriteSlotWallpaperDownload(saveFixture,render,CancellationToken.None);
            WriteSlotWallpaperDownload(saveFixture,render,CancellationToken.None);
            CheckStudio(DecodeSlotWall(File.ReadAllBytes(saveFixture),7680,1,1)!=null,"Downloads save a valid PNG and support explicit replace");
            var downloaded=Task.Run(()=>ReadSlotWallThumbnailFile(saveFixture,CancellationToken.None)).GetAwaiter().GetResult();
            CheckStudio(downloaded!=null&&downloaded.Item1.IsFrozen&&downloaded.Item1.PixelWidth==1&&downloaded.Item2=="warm",
                "A downloaded wallpaper supplies its preview directly from the saved PNG without internet");
            var large=BitmapSource.Create(800,450,96,96,PixelFormats.Bgr32,null,new byte[800*450*4],800*4);
            WriteSlotWallpaperDownload(saveFixture,large,CancellationToken.None);
            var scaled=ReadSlotWallThumbnailFile(saveFixture,CancellationToken.None);
            CheckStudio(scaled!=null&&scaled.Item1.PixelWidth==640&&scaled.Item1.PixelHeight==360,
                "A saved wallpaper is downsampled to the thumbnail size without keeping the full-resolution image");
            File.WriteAllBytes(saveFixture,new byte[12]);
            CheckStudio(ReadSlotWallThumbnailFile(saveFixture,CancellationToken.None)==null,"Invalid private thumbnail content is ignored");
        }finally{if(File.Exists(saveFixture))File.Delete(saveFixture);}
        var preview=Task.Run(()=>DecodeSlotWallThumbnail(previewBytes,CancellationToken.None)).GetAwaiter().GetResult();
        CheckStudio(preview!=null&&preview.Item1.IsFrozen&&preview.Item1.PixelWidth==1&&preview.Item2=="warm",
            "Wallpaper thumbnails and their color can be decoded on a worker and displayed on the UI");
        var originalRow=new SlotWallGridItem{PreviewItem=sourceFixture,Image=new Image(),Alt=new TextBlock()};
        originalRow.BindPreview();
        CheckStudio(!originalRow.Started&&originalRow.Alt.Visibility==Visibility.Visible,"An uncached wallpaper shows its preview placeholder");
        sourceFixture.Display=preview.Item1;sourceFixture.Color=preview.Item2;
        var repaintedVariant=CatalogCropVariant(sourceFixture,true);
        var repaintedRow=new SlotWallGridItem{PreviewItem=sourceFixture,Image=new Image(),Alt=new TextBlock()};
        repaintedRow.BindPreview();
        CheckStudio(repaintedVariant.CatalogCropWide&&repaintedRow.Started&&ReferenceEquals(repaintedRow.Image.Source,preview.Item1)&&
            repaintedRow.Alt.Visibility==Visibility.Collapsed&&!SlotWallMatches(sourceFixture,0,1,0,"cool"),
            "A repaint of a 16:9 result keeps the decoded preview and learned color on its original source");
        sourceFixture.Display=null;repaintedRow.BindPreview();
        CheckStudio(!repaintedRow.Started&&repaintedRow.Image.Source==null&&repaintedRow.Alt.Visibility==Visibility.Visible,
            "An evicted wallpaper preview releases the image and can be loaded again");
        originalRow.Card=new Border();repaintedRow.Card=new Border();
        var countFixture=new[]{originalRow,repaintedRow};
        CheckStudio(CountVisibleSlotWallResults(countFixture)==2,"Detected results count even before the tab is loaded");
        repaintedRow.Card.Visibility=Visibility.Collapsed;
        CheckStudio(CountVisibleSlotWallResults(countFixture)==1,"A late color filter removes the hidden card from the visible count");
        originalRow.Card.Visibility=Visibility.Collapsed;
        CheckStudio(CountVisibleSlotWallResults(countFixture)==0,"The last hidden card triggers the no-match state");
        using(var cancelled=new CancellationTokenSource()){
            cancelled.Cancel();bool skipped=false;
            try{DecodeSlotWallThumbnail(previewBytes,cancelled.Token);}catch(OperationCanceledException){skipped=true;}
            CheckStudio(skipped,"Cancelled thumbnail requests skip decoding");
        }
        var dry=SlotWallLocal();var sample=SlotWallLocalBitmap(1,false);
        CheckStudio(dry.Length==57&&dry.Select(x=>x.Key).Distinct().Count()==57&&sample.PixelWidth==520&&sample.IsFrozen&&
            dry.All(x=>x.Width==3840&&x.Height==2160&&SlotWallNativeId(x.Key)==x.Local)&&SlotWallNativeId("slot:022")==0&&SlotWallNativeId("slot:58")==0,
            "Offline collection has 57 stable, restorable 4K favorites");
        var familyPixels=new HashSet<int>();
        for(int id=22;id<=52;id+=6){
            byte[] pixel=new byte[4];
            SlotWallLocalBitmap(id,false).CopyPixels(new Int32Rect(100,50,1,1),pixel,4,0);
            familyPixels.Add(BitConverter.ToInt32(pixel,0));
        }
        CheckStudio(familyPixels.Count==6,"Six new offline visual families render distinct swatches");
        byte[] first=new byte[4],second=new byte[4],third=new byte[4];
        SlotWallLocalBitmap(4,false).CopyPixels(new Int32Rect(100,50,1,1),first,4,0);
        SlotWallLocalBitmap(10,false).CopyPixels(new Int32Rect(100,50,1,1),second,4,0);
        SlotWallLocalBitmap(16,false).CopyPixels(new Int32Rect(100,50,1,1),third,4,0);
        CheckStudio(!first.SequenceEqual(second)&&!first.SequenceEqual(third)&&!second.SequenceEqual(third),
            "Orbit, Horizon and Glass render distinct swatches offline");
        var search=Uri.UnescapeDataString(SlotWallSearchRequest(WallpaperTopics.Single(x=>x.En=="Space").Query,3,20));
        var response=new SlotWallReply{@continue=new Dictionary<string,object>{{"gsroffset",40}}};
        CheckStudio(WallpaperTopics.Length>=18&&search.Contains("nebula Hubble filew:>2159 fileh:>2159")&&search.EndsWith("gsroffset=20",StringComparison.Ordinal)&&
            SlotWallNext(response,20)=="40"&&SlotWallNext(response,40)==null,
            "Discovery topics search at the requested size and only follow forward-moving bounded cursors");
        var tour=new SlotWallDiscoverCursor();
        CheckStudio(tour.Topic()==0&&tour.Offset(0)==0,"Discover begins without a search string");
        tour.Advance(0,"20");
        for(int i=1;i<WallpaperTopics.Length;i++){CheckStudio(tour.Topic()==i,"Discover rotates all subjects: "+i);tour.Advance(i,null);}
        CheckStudio(tour.Topic()==0&&tour.Offset(0)==20,"Discover resumes the next page of a subject");
        tour.Advance(0,null);CheckStudio(tour.Topic()<0,"Discover stops when all subjects run out");
        CheckStudio(SlotWallSha(Encoding.ASCII.GetBytes("abc"),true)=="a9993e364706816aba3e25717850c26c9cd0d89d"&&
            SlotWallSha(Encoding.ASCII.GetBytes("abc"),false).Length==31,"Wallpaper integrity uses the official SHA-1 representation");
        var info=new SlotWallInfo{url="https://upload.wikimedia.org/wikipedia/commons/a/a0/Fixture.jpg",thumburl="https://upload.wikimedia.org/wikipedia/commons/thumb/a/a0/Fixture.jpg/640px-Fixture.jpg",
            descriptionurl="https://commons.wikimedia.org/wiki/File:Fixture.jpg",width=2400,height=1400,size=40000,mime="image/jpeg",sha1="a9993e364706816aba3e25717850c26c9cd0d89d",
            extmetadata=new Dictionary<string,SlotWallValue>{{"Artist",new SlotWallValue{value="<b>Artist</b>"}},{"LicenseShortName",new SlotWallValue{value="CC BY 4.0"}},{"LicenseUrl",new SlotWallValue{value="https://creativecommons.org/licenses/by/4.0/"}}}};
        var exact=new SlotWallPage{pageid=21,title="File:Fixture.jpg",imageinfo=new[]{info}};
        CheckStudio(ReadSlotWallPage(exact)!=null&&ReadSlotWallPage(exact).Artist=="Artist","Wallpaper card carries verified source and author");
        info.thumburl="https://thumb.wikimedia.org/wikipedia/commons/thumb/a/a0/Fixture.jpg/960px-Fixture.jpg?utm_source=commons.wikimedia.org";
        info.width=3840;info.height=2160;
        var modern=ReadSlotWallPage(exact);
        CheckStudio(modern!=null&&SlotWallThumbnail(modern).Host=="thumb.wikimedia.org"&&SlotWallThumbnail(modern).Query==""&&
            SlotWallPhotoSize(modern,3)&&!SlotWallPhotoSize(new SlotWallItem{Width=2160,Height=2160},3),
            "Current Wikimedia CDN previews are accepted without tracking; exact 3840 x 2160 photos qualify");
        var photoSearch=Uri.UnescapeDataString(SlotWallPhotoRequest(0,"forest",3,20));
        CheckStudio(SlotWallPhotoCategories.Length==7&&photoSearch.Contains("incategory:\"Featured pictures of landscapes\" forest filew:>2159 fileh:>2159")&&
            photoSearch.Contains("filemime:jpeg")&&photoSearch.EndsWith("gsroffset=20",StringComparison.Ordinal)&&
            SlotWallCommonsThumb("https://thumb.wikimedia.org.evil.test/wikipedia/commons/thumb/a.jpg")==null&&
            SlotWallCommonsThumb("https://thumb.wikimedia.org/unauthorized/a.jpg")==null,
            "Photo feed uses bounded curated categories, carries searches across pages and rejects unrelated domains");
        info.extmetadata["Restrictions"]=new SlotWallValue{value="personality"};
        CheckStudio(ReadSlotWallPage(exact)==null,"Uncertain reuse rights exclude a wallpaper instead of assuming permission");
    }
}
