using System.Globalization;

public partial class Desk {
    static bool englishUi,englishSelfTest;
    static readonly CultureInfo uiRussian=new CultureInfo("ru-RU"),uiEnglish=new CultureInfo("en-US");
    static CultureInfo UiCulture {get{return englishUi?uiEnglish:uiRussian;}}
    static string L(string russian,string english){return englishUi?english:russian;}
    static readonly string[] englishWidgetNames={"Music","Media","Clock","Note","Weather","Calendar","Builder","Sketch note","Exchange rates","PC Pulse","Launcher","Today’s Tasks","Device Battery","Ping and Packet Loss"};
    static string DefaultWidgetName(int i){return i>=0&&i<names.Length?(englishUi?englishWidgetNames[i]:names[i]):"";}
    static string PaletteName(AppPalette p){
        if(!englishUi)return p.Name;
        switch(p.Id){
            case "Paper":return "Light";
            case "Vinyl":return "Contrast";
            case "Orchid":return "Orchid";
            case "Pixel Arcade":return "Arcade";
            case "Sorbet":return "Sorbet";
            case "Glacier":return "Glacier";
            default:return "Graphite";
        }
    }
    static string SectionName(string value){
        switch(value){
            case "Библиотека":return L(value,"Library");
            case "Мои виджеты":return L(value,"My Widgets");
            case "Конструктор":return L(value,"Builder");
            case "Обои":return L(value,"Wallpapers");
            case "Настройки":return L(value,"Settings");
            default:return value;
        }
    }
    static string FilterName(string value){
        switch(value){
            case "Все":return L(value,"All");
            case "Системные":return L(value,"Built-in");
            case "Мои":return L(value,"Custom");
            case DesktopFilter:return L(value,"On desktop");
            case FavoritesFilter:return L(value,"Liked");
            default:return value;
        }
    }
    void RestartForLanguage(){
        if(IsDesignSelfTest)return;
        try{
            var flags="--language-restart "+System.Diagnostics.Process.GetCurrentProcess().Id+(IsDesignPreview?" --redesign-preview":"");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(OwnPath,flags){UseShellExecute=false});
            Quit();
        }catch(System.ComponentModel.Win32Exception){
            System.Windows.MessageBox.Show(this,L("Не удалось перезапустить Slot. Закройте его через трей и откройте снова.","Could not restart Slot. Quit from the tray and open it again."),BrandName);
        }
    }
    static bool WaitForLanguageRestart(string[] args){
        if(args.Length==0||args[0]!="--language-restart")return true;
        int previous;
        if(args.Length<2||!int.TryParse(args[1],out previous)||previous<=0)return false;
        try{using(var owner=System.Diagnostics.Process.GetProcessById(previous)){
            if(!System.String.Equals(owner.MainModule.FileName,OwnPath,System.StringComparison.OrdinalIgnoreCase))return false;
            return owner.WaitForExit(10000);
        }}catch(System.ArgumentException){return true;}catch(System.InvalidOperationException){return true;}catch(System.ComponentModel.Win32Exception){return false;}
    }
    static string StickyName(string value){
        if(value==Lemon)return L(value,"Sticky · lemon");
        if(value==Mint)return L(value,"Sticky · mint");
        if(value==Rose)return L(value,"Sticky · rose");
        return value;
    }
}
