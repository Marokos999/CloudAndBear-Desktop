namespace CloudAndBear.Ui.ViewModels;

/// <summary>Ikone kao putanje na mreži 16x16 (crta ih Path sa Stroke, bez popune).</summary>
public static class Icons
{
    public const string Terminal = "M2,4 L6,8 L2,12 M8,12 L14,12";

    public const string Network =
        "M2,6 A8,8 0 0 1 14,6 M4.2,8.6 A5,5 0 0 1 11.8,8.6 M6.4,11.2 A2,2 0 0 1 9.6,11.2 M8,13.4 L8,13.5";

    // stanje veze u traci (Network je pun Wi-Fi znak)
    public const string WifiMedium = "M4.2,8.6 A5,5 0 0 1 11.8,8.6 M6.4,11.2 A2,2 0 0 1 9.6,11.2 M8,13.4 L8,13.5";

    public const string WifiWeak = "M6.4,11.2 A2,2 0 0 1 9.6,11.2 M8,13.4 L8,13.5";

    public const string Wired = "M2.5,3 H13.5 V10 H11 V13 H5 V10 H2.5 Z M5.5,5.5 V7.5 M8,5.5 V7.5 M10.5,5.5 V7.5";

    public const string Slash = "M2.5,2.5 L13.5,13.5";

    // zvuk: zvučnik, a talasi po jačini ili krstić kad je utišan
    private const string Speaker = "M2,6 H4.5 L8,3 V13 L4.5,10 H2 Z";

    public const string SoundOff = Speaker + " M10.5,6 L14.5,10 M14.5,6 L10.5,10";

    public const string SoundLow = Speaker + " M10,6 A2.8,2.8 0 0 1 10,10";

    public const string SoundMedium = SoundLow + " M11.6,4.4 A5,5 0 0 1 11.6,11.6";

    public const string SoundHigh = SoundMedium + " M13.2,2.8 A7.2,7.2 0 0 1 13.2,13.2";

    // svetlina: sunce
    public const string Brightness =
        "M11,8 A3,3 0 1 1 5,8 A3,3 0 1 1 11,8 M8,1.5 V3 M8,13 V14.5 M1.5,8 H3 M13,8 H14.5 M3.4,3.4 L4.5,4.5 M11.5,11.5 L12.6,12.6 M12.6,3.4 L11.5,4.5 M4.5,11.5 L3.4,12.6";

    // USB stik
    public const string Usb = "M5.5,5.5 V1.5 H10.5 V5.5 M4,5.5 H12 V12.5 A2,2 0 0 1 10,14.5 H6 A2,2 0 0 1 4,12.5 Z M7,3 V3.5 M9,3 V3.5";

    public const string Bluetooth = "M4.5,5 L11.5,11 L8,14.5 V1.5 L11.5,5 L4.5,11";

    // paket sa strelicom nadole (instalacija)
    public const string Software = "M2.5,9.5 V14 H13.5 V9.5 M8,2 V9.5 M5,6.5 L8,9.5 L11,6.5";

    public const string Folder = "M1.5,3.5 H6 L7.5,5 H14.5 V13 H1.5 Z";

    public const string File = "M3.5,1.5 H9.5 L12.5,4.5 V14.5 H3.5 Z M9.5,1.5 V4.5 H12.5";

    // prozor spoljnog programa
    public const string Program = "M1.5,3 H14.5 V13 H1.5 Z M1.5,6 H14.5 M3.5,4.5 H3.6 M5.5,4.5 H5.6";

    // olovka (uređivač teksta)
    public const string Edit = "M2.5,13.5 L3.5,10 L10.5,3 L13,5.5 L6,12.5 Z M9,4.5 L11.5,7";

    // slika: okvir, sunce i brda
    public const string Image = "M2,3 H14 V13 H2 Z M2.5,12 L6,8 L8.5,10.5 L10.5,8.5 L13.5,12 M10.5,5.5 L10.6,5.5";

    // servisi: tri reda sa tačkama
    public const string Services = "M2,4 H3 M5.5,4 H14 M2,8 H3 M5.5,8 H14 M2,12 H3 M5.5,12 H14";

    public const string Containers =
        "M8,1.5 L14,4.75 L14,11.25 L8,14.5 L2,11.25 L2,4.75 Z M2,4.75 L8,8 L14,4.75 M8,8 L8,14.5";

    public const string Kubernetes =
        "M8,1.5 L13.6,4.75 L13.6,11.25 L8,14.5 L2.4,11.25 L2.4,4.75 Z M10,8 A2,2 0 1 1 6,8 A2,2 0 1 1 10,8";

    public const string System = "M2.5,11.5 A6,6 0 1 1 13.5,11.5 M8,10 L11,6.5";

    // zupčanik (sunce je svetlina)
    public const string Settings =
        "M12.8,6.5 L14.4,6.8 V9.2 L12.8,9.5 L12.5,10.3 L13.4,11.6 L11.6,13.4 L10.3,12.5 L9.5,12.8 L9.2,14.4 H6.8 L6.5,12.8 L5.7,12.5 L4.4,13.4 L2.6,11.6 L3.5,10.3 L3.2,9.5 L1.6,9.2 V6.8 L3.2,6.5 L3.5,5.7 L2.6,4.4 L4.4,2.6 L5.7,3.5 L6.5,3.2 L6.8,1.6 H9.2 L9.5,3.2 L10.3,3.5 L11.6,2.6 L13.4,4.4 L12.5,5.7 Z M10.2,8 A2.2,2.2 0 1 1 5.8,8 A2.2,2.2 0 1 1 10.2,8";

    public const string Style ="M8,2 C8,2 3.5,7 3.5,10 A4.5,4.5 0 0 0 12.5,10 C12.5,7 8,2 8,2 Z";

    public const string Lock = "M3.5,7.5 H12.5 V13.5 H3.5 Z M5.5,7.5 V5.5 A2.5,2.5 0 0 1 10.5,5.5 V7.5";

    public const string Restart = "M13,8 A5,5 0 1 1 11.5,4.5 M13,2.5 V5.5 H10";

    public const string Power = "M8,2 V7.5 M4.6,4.6 A5,5 0 1 0 11.4,4.6";

    // mirovanje (mesec) i odjava (vrata sa strelicom)
    public const string Suspend = "M13.5,9.5 A6,6 0 1 1 6.5,2.5 A4.5,4.5 0 0 0 13.5,9.5 Z";

    public const string Logout = "M6,2.5 H3 V13.5 H6 M7,8 H14 M11.5,5.5 L14,8 L11.5,10.5";

    public const string Battery = "M1.5,5 H12 V11 H1.5 Z M12,7 H14 V9 H12";

    public const string Bolt = "M9,1.5 L4.5,9 H8 L7,14.5 L11.5,7 H8 Z";

    public const string Maximize ="M3.5,3.5 H12.5 V12.5 H3.5 Z";

    public const string Restore = "M5.5,5.5 H12.5 V12.5 H5.5 Z M3.5,10 V3.5 H10";

    // traka i ono iznad nje
    public const string ChevronUp = "M3.5,10.5 L8,6 L12.5,10.5";

    public const string ChevronDown = "M3.5,5.5 L8,10 L12.5,5.5";

    public const string ChevronRight = "M6,3.5 L10.5,8 L6,12.5";

    public const string Close = "M3.5,3.5 L12.5,12.5 M12.5,3.5 L3.5,12.5";

    public const string Minus = "M3,8 H13";

    public const string Plus = "M3,8 H13 M8,3 V13";

    public const string Play = "M5,3.5 L12.5,8 L5,12.5 Z";

    public const string Pause = "M4.5,3.5 H7 V12.5 H4.5 Z M9,3.5 H11.5 V12.5 H9 Z";

    public const string SkipNext = "M3.5,3.5 L10,8 L3.5,12.5 Z M11,3.5 H12.5 V12.5 H11 Z";

    public const string SkipPrevious = "M12.5,3.5 L6,8 L12.5,12.5 Z M3.5,3.5 H5 V12.5 H3.5 Z";

    public const string Stop = "M4.5,4.5 H11.5 V11.5 H4.5 Z";

    // kutija sa plusom: instaler
    public const string Installer = "M2.5,5 H13.5 V14 H2.5 Z M2.5,5 L4.5,2 H11.5 L13.5,5 M8,7.5 V11.5 M6,9.5 H10";

    // okruženja u doku: beskonačna petlja (DevOps), oblak (Cloud i Platform) i tri povezana čvora (Network)
    public const string EnvDevOps =
        "M8,8 C9.5,5.5 10.8,4.5 12,4.5 A3.5,3.5 0 0 1 12,11.5 C10.8,11.5 9.5,10.5 8,8 C6.5,5.5 5.2,4.5 4,4.5 A3.5,3.5 0 0 0 4,11.5 C5.2,11.5 6.5,10.5 8,8 Z";

    public const string EnvCloud = "M4.5,12.5 A3,3 0 0 1 4.2,6.6 A4,4 0 0 1 11.8,5.6 A3.5,3.5 0 0 1 11.5,12.5 Z";

    public const string EnvNetwork =
        "M9.5,3.5 A1.5,1.5 0 1 1 6.5,3.5 A1.5,1.5 0 1 1 9.5,3.5 M5,12.5 A1.5,1.5 0 1 1 2,12.5 A1.5,1.5 0 1 1 5,12.5 " +
        "M14,12.5 A1.5,1.5 0 1 1 11,12.5 A1.5,1.5 0 1 1 14,12.5 M8,5 V8 M8,8 L3.8,11.2 M8,8 L12.2,11.2";

    // kvačica (izabrana pozadina)
    public const string Check = "M3.5,8.5 L6.5,11.5 L12.5,4.5";

    // bočna traka: tema (kružić sa pola popune), birač boje, snimak ekrana i tastatura (prečice)
    public const string ThemeToggle = "M8,2.5 A5.5,5.5 0 1 0 8,13.5 A5.5,5.5 0 1 0 8,2.5 M8,2.5 V13.5";

    public const string Picker = "M10.5,2.5 L13.5,5.5 L6,13 H3 V10 Z M9,4 L12,7";

    public const string Screenshot = "M2,5 H4.5 L5.5,3.5 H10.5 L11.5,5 H14 V12.5 H2 Z M10,8.5 A2,2 0 1 1 6,8.5 A2,2 0 1 1 10,8.5";

    // ikone alatki i mesta (traka alatki u Fajlovima i Uređivaču, bočna traka Podešavanja)
    public const string Home = "M2,8 L8,2.5 L14,8 M3.5,7 V13.5 H12.5 V7";
    public const string Download = "M8,2.5 V10.5 M4.5,7.5 L8,11 L11.5,7.5 M3,13.5 H13";
    public const string Trash = "M3,4.5 H13 M6,4.5 V2.5 H10 V4.5 M4.5,4.5 L5,13.5 H11 L11.5,4.5 M7,7 V11 M9,7 V11";
    public const string Computer = "M2,3 H14 V11 H2 Z M6,13.5 H10 M8,11 V13.5";
    public const string ArrowUp = "M8,13 V3.5 M4,7 L8,3 L12,7";
    public const string Copy = "M5.5,5.5 H13.5 V13.5 H5.5 Z M2.5,10.5 V2.5 H10.5";
    public const string Cut = "M2.5,12 A1.5,1.5 0 1 0 5.5,12 A1.5,1.5 0 1 0 2.5,12 M10.5,12 A1.5,1.5 0 1 0 13.5,12 A1.5,1.5 0 1 0 10.5,12 M5,10.8 L11,2.5 M11,10.8 L5,2.5";
    public const string Paste = "M4,3.5 H3 V14 H13 V3.5 H12 M5.5,2.5 H10.5 V5 H5.5 Z";
    public const string FolderPlus = "M1.5,4 H6 L7.5,5.5 H14.5 V13 H1.5 Z M8,7.5 V11 M6.25,9.25 H9.75";
    public const string Search = "M10.5,7 A3.5,3.5 0 1 1 3.5,7 A3.5,3.5 0 1 1 10.5,7 M9.6,9.6 L13.5,13.5";
    public const string Save = "M2.5,2.5 H11 L13.5,5 V13.5 H2.5 Z M5,2.5 V6 H10 V2.5 M5,13.5 V9.5 H11 V13.5";
    public const string Undo = "M3,6.5 H10 A3.5,3.5 0 0 1 10,13.5 H6 M5.5,4 L3,6.5 L5.5,9";
    public const string Redo = "M13,6.5 H6 A3.5,3.5 0 0 0 6,13.5 H10 M10.5,4 L13,6.5 L10.5,9";
    public const string FilePlus = "M4,1.5 H9.5 L12.5,4.5 V14.5 H4 Z M8,7 V11 M6,9 H10";
    public const string Mouse = "M8,1.5 A4,4 0 0 1 12,5.5 V10.5 A4,4 0 0 1 4,10.5 V5.5 A4,4 0 0 1 8,1.5 M8,4 V6.5";
    public const string Printer = "M4.5,5.5 V2.5 H11.5 V5.5 M4.5,11 H2.5 V5.5 H13.5 V11 H11.5 M4.5,9 H11.5 V13.5 H4.5 Z";
    public const string User = "M10.5,5 A2.5,2.5 0 1 1 5.5,5 A2.5,2.5 0 1 1 10.5,5 M3,13.5 A5,5 0 0 1 13,13.5";
    public const string Clock = "M14,8 A6,6 0 1 1 2,8 A6,6 0 1 1 14,8 M8,4.5 V8 L10.5,9.5";
    public const string Touchpad = "M2.5,3 H13.5 V13 H2.5 Z M2.5,10 H13.5 M8,10 V13";
    public const string Refresh = "M13,8 A5,5 0 1 1 11.5,4.4 M11.5,1.8 V4.6 H8.7";
    public const string ChevronLeft = "M10,3.5 L5.5,8 L10,12.5";
    public const string Link = "M6.5,9.5 L9.5,6.5 M7,4.5 L8.5,3 A2.5,2.5 0 0 1 13,7.5 L11.5,9 M9,11.5 L7.5,13 A2.5,2.5 0 0 1 3,8.5 L4.5,7";
    public const string Apps = "M2.5,2.5 H6.5 V6.5 H2.5 Z M9.5,2.5 H13.5 V6.5 H9.5 Z M2.5,9.5 H6.5 V13.5 H2.5 Z M9.5,9.5 H13.5 V13.5 H9.5 Z";
    public const string Star = "M8,2 L9.8,6 L14,6.4 L10.8,9.2 L11.8,13.5 L8,11.2 L4.2,13.5 L5.2,9.2 L2,6.4 L6.2,6 Z";
    public const string Globe = "M14,8 A6,6 0 1 1 2,8 A6,6 0 1 1 14,8 M2,8 H14 M8,2 C5.5,4 5.5,12 8,14 M8,2 C10.5,4 10.5,12 8,14";
    public const string Camera = "M1.5,5 H10.5 V12 H1.5 Z M10.5,7.5 L14.5,5.5 V11.5 L10.5,9.5 M4,7.5 L4.1,7.5";
    public const string Calculator = "M3.5,1.5 H12.5 V14.5 H3.5 Z M5.5,3.5 H10.5 V6 H5.5 Z M5.5,8.5 H6.5 M7.5,8.5 H8.5 M9.5,8.5 H10.5 M5.5,10.5 H6.5 M7.5,10.5 H8.5 M9.5,10.5 H10.5 M5.5,12.5 H6.5 M7.5,12.5 H8.5 M9.5,12.5 H10.5";
    public const string Keyboard = "M1.5,4.5 H14.5 V11.5 H1.5 Z M4,7 H4.1 M6.5,7 H6.6 M9,7 H9.1 M11.5,7 H11.6 M5,9.5 H11";

    // štit sa kvačicom (okruženje Security)
    public const string EnvSecurity =
        "M8,1.5 L13.5,3.5 V8 C13.5,11 11,13.3 8,14.5 C5,13.3 2.5,11 2.5,8 V3.5 Z M5.5,8 L7.3,9.8 L10.6,6.3";

    // zvono precrtano: ne uznemiravaj
    public const string BellOff = "M4,11.5 V7 A4,4 0 0 1 6,3.6 M8.5,3 A4,4 0 0 1 12,7 V9 M4,11.5 H10 M7,13.5 H9 M2.5,2.5 L13.5,13.5";
}
