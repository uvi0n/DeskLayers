using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

public partial class Desk {
    static readonly Lazy<HttpClient> musicCreditHttp=new Lazy<HttpClient>(() => {
        var client=new HttpClient{Timeout=TimeSpan.FromSeconds(5),MaxResponseContentBufferSize=640*1024};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Slot/1.3.18 (+https://github.com/uvi0n/Slot)");
        return client;
    });
    sealed class CreditCacheEntry {public DateTime Until;public string Credits;}
    readonly Dictionary<string,CreditCacheEntry> trackCreditCache=new Dictionary<string,CreditCacheEntry>(StringComparer.Ordinal);
    bool checkingTrackCredits;
    DateTime nextCreditRequest;
    static string CreditField(IDictionary<string,object> node,string key){
        object value;
        return node!=null&&node.TryGetValue(key,out value)?(value as string??"").Trim():"";
    }
    static IEnumerable<IDictionary<string,object>> CreditChildren(IDictionary<string,object> node,string key){
        object value;
        return node!=null&&node.TryGetValue(key,out value)&&value is object[]?
            ((object[])value).OfType<IDictionary<string,object>>():Enumerable.Empty<IDictionary<string,object>>();
    }
    static string CreditKeyText(string value){
        var text=(value??"").Trim();
        try{text=text.Normalize(NormalizationForm.FormKC);}catch(ArgumentException){}
        return String.Join(" ",text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    }
    static string CreditSearchQuoted(string name){return "\""+name.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";}
    static string ExtractTrackCredits(string raw,string title,string primary,string album,int seconds){
        var root=new JavaScriptSerializer().DeserializeObject(raw) as IDictionary<string,object>;
        var expectedTitle=CreditKeyText(title);var expectedArtist=CreditKeyText(primary);var expectedAlbum=CreditKeyText(album);
        var matches=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var recording in CreditChildren(root,"recordings")){
            if(CreditKeyText(CreditField(recording,"title"))!=expectedTitle)continue;
            object length;
            if(!recording.TryGetValue("length",out length)||!(length is int)||Math.Abs((long)(int)length-seconds*1000L)>2200)continue;
            if(!CreditChildren(recording,"releases").Any(r=>CreditKeyText(CreditField(r,"title"))==expectedAlbum&&
                CreditField(r,"status").Equals("Official",StringComparison.OrdinalIgnoreCase)))continue;
            var artists=CreditChildren(recording,"artist-credit").Select(x=>CreditField(x,"name")).ToArray();
            if(artists.Length<1||artists.Length>8||artists.Any(x=>x.Length==0||x.Length>100||x.Any(Char.IsControl))||
                CreditKeyText(artists[0])!=expectedArtist)continue;
            var ids=artists.Select(CreditKeyText).Distinct(StringComparer.Ordinal).ToArray();
            if(ids.Length!=artists.Length)continue;
            string signature=String.Join("\n",ids);
            if(!matches.ContainsKey(signature))matches.Add(signature,artists.Length>1?String.Join(", ",artists):null);
        }
        // Even a solo credit on another equally plausible match makes the result ambiguous.
        return matches.Count==1?matches.Values.First():null;
    }
    string CurrentCreditKey(){
        if(!p.StudioTrackCredits||IsDesignPreview||IsDesignSelfTest||WidgetsSuppressed||quitting||
            readingTrack||!studioTrackHasMetadata||session==null||!ReferenceEquals(session,presentedMedia))return null;
        try{if((session.SourceAppUserModelId??"").IndexOf("spotify",StringComparison.OrdinalIgnoreCase)<0)return null;}
        catch(System.Runtime.InteropServices.COMException){return null;}
        catch(InvalidOperationException){return null;}
        if(!WidgetInstances("music").Any(id=>tiles.ContainsKey(id)&&p.Layout[id].Visible&&p.Layout[id].Artist))return null;
        var title=lyricTrackTitle;var single=lyricTrackArtist;var album=studioTrackAlbum;
        if(String.IsNullOrWhiteSpace(title)||title.Length>180||String.IsNullOrWhiteSpace(single)||single.Length>100||
            String.IsNullOrWhiteSpace(album)||album.Length>180||duration.TotalSeconds<10||duration.TotalHours>2||
            single.IndexOf(',')>=0||single.IndexOf(" & ",StringComparison.Ordinal)>=0||
            single.IndexOf(" feat",StringComparison.OrdinalIgnoreCase)>=0)return null;
        return CreditKeyText(title)+"\n"+CreditKeyText(single)+"\n"+CreditKeyText(album)+"\n"+
            ((int)Math.Round(duration.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
    }
    string DisplayedTrackArtist(){
        if(!p.StudioTrackCredits||trackCreditCache.Count==0)return performer;
        string key=CurrentCreditKey();CreditCacheEntry hit;
        return key!=null&&trackCreditCache.TryGetValue(key,out hit)&&hit.Until>DateTime.UtcNow?
            hit.Credits??performer:performer;
    }
    void PaintTrackCredit(){
        var value=DisplayedTrackArtist();
        if(artist.Text==value)return;
        artist.Text=value;PaintReplicaMusic(CurrentMediaSeconds());
        if(blockPanels.Count>0&&!studioFocus)RefreshBlocks();
    }
    async void QueueTrackCredits(){
        if(checkingTrackCredits)return;
        string key=CurrentCreditKey();if(key==null)return;
        CreditCacheEntry old;
        if(trackCreditCache.TryGetValue(key,out old)&&old.Until>DateTime.UtcNow){PaintTrackCredit();return;}
        checkingTrackCredits=true;
        try{
            int delay=(int)Math.Max(800,Math.Min(45000,(nextCreditRequest-DateTime.UtcNow).TotalMilliseconds));
            await Task.Delay(delay);
            if(key!=CurrentCreditKey()||DateTime.UtcNow<nextCreditRequest)return;
            var t=lyricTrackTitle;var a=lyricTrackArtist;var album=studioTrackAlbum;int seconds=(int)Math.Round(duration.TotalSeconds);
            nextCreditRequest=DateTime.UtcNow.AddSeconds(2);
            string credits=null;
            TimeSpan lifetime=TimeSpan.FromMinutes(20);
            try{
                var query="recording:"+CreditSearchQuoted(t)+" AND artist:"+CreditSearchQuoted(a);
                var url="https://musicbrainz.org/ws/2/recording?fmt=json&limit=12&query="+Uri.EscapeDataString(query);
                var raw=await musicCreditHttp.Value.GetStringAsync(url);
                credits=await Task.Run(()=>ExtractTrackCredits(raw,t,a,album,seconds));
                if(credits!=null)lifetime=TimeSpan.FromHours(6);
            }catch(HttpRequestException){nextCreditRequest=DateTime.UtcNow.AddSeconds(45);lifetime=TimeSpan.FromMinutes(2);}
            catch(TaskCanceledException){nextCreditRequest=DateTime.UtcNow.AddSeconds(45);lifetime=TimeSpan.FromMinutes(2);}
            catch(ArgumentException){}
            catch(InvalidOperationException){}
            if(trackCreditCache.Count>=256)trackCreditCache.Remove(trackCreditCache.OrderBy(x=>x.Value.Until).First().Key);
            trackCreditCache[key]=new CreditCacheEntry{Credits=credits,Until=DateTime.UtcNow+lifetime};
            if(key==CurrentCreditKey())PaintTrackCredit();
        }finally{
            checkingTrackCredits=false;
            var current=CurrentCreditKey();
            if(current!=null&&current!=key)QueueTrackCredits();
        }
    }
    static void CheckTrackCreditMatching(){
        const string credit="{\"title\":\"AQUAFINA\",\"length\":170000,\"artist-credit\":[{\"name\":\"Kai Angel\"},{\"name\":\"9mice\"}],\"releases\":[{\"title\":\"HEAVY METAL\",\"status\":\"Official\"}]}";
        var data="{\"recordings\":["+credit+"]}";
        CheckStudio(new Profile().StudioTrackCredits&&new JavaScriptSerializer().Deserialize<Profile>("{\"StudioTrackCredits\":false}").StudioTrackCredits==false,
            "Track credit lookup defaults on and respects saved opt-out");
        CheckStudio(ExtractTrackCredits(data,"AQUAFINA","Kai Angel","HEAVY METAL",169)=="Kai Angel, 9mice"&&
            ExtractTrackCredits(data,"AQUAFINA","Kai Angel","OTHER",169)==null&&
            ExtractTrackCredits(data,"AQUAFINA","Kai Angel","HEAVY METAL",178)==null&&
            ExtractTrackCredits(data,"AQUAFINA","Another Artist","HEAVY METAL",170)==null,
            "Track credits require matching title, lead artist, official album and duration");
        var conflict="{\"recordings\":["+credit+","+credit.Replace("9mice","Someone else")+"]}";
        CheckStudio(ExtractTrackCredits(conflict,"AQUAFINA","Kai Angel","HEAVY METAL",170)==null,
            "Conflicting credits never replace the local artist");
    }
}
