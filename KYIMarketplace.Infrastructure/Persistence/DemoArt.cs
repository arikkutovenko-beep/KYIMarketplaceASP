namespace KYIMarketplace.Infrastructure.Persistence;

/// <summary>
/// Прості SVG-ілюстрації для демо-каталогу (сріблястий стиль з лаймовим акцентом).
/// Це заглушки: справжні фото завантажуються в адмінці або в кабінеті продавця.
/// </summary>
internal static class DemoArt
{
    private const string Accent = "#C6FF33";

    private static readonly Dictionary<string, (string Light, string Dark)> Tones = new()
    {
        ["silver"] = ("#F4F5F6", "#8E9295"), ["black"] = ("#5A5D5A", "#141613"), ["white"] = ("#FFFFFF", "#CFD2D0"),
        ["beige"] = ("#F3EADB", "#B9A88A"), ["brown"] = ("#B08562", "#5A3A25"), ["pink"] = ("#F6D5D8", "#C98F95"),
        ["green"] = ("#A9C47F", "#4B6330"), ["orange"] = ("#F2AE6E", "#B3601D"), ["red"] = ("#E58474", "#9C2F20"), ["grey"] = ("#C3C6C3", "#6B6F6B")
    };

    // Фігури намальовані в полі 600x600; {M} - металевий градієнт, {D} - темна деталь, {A} - акцент
    private static readonly Dictionary<string, string> Shapes = new()
    {
        ["headphones"] = "<path d='M150 350V290a150 150 0 0 1 300 0v60' fill='none' stroke='{M}' stroke-width='34'/><rect x='112' y='310' width='86' height='150' rx='40' fill='{M}'/><rect x='402' y='310' width='86' height='150' rx='40' fill='{M}'/><rect x='186' y='326' width='12' height='118' rx='6' fill='{A}'/><rect x='402' y='326' width='12' height='118' rx='6' fill='{A}'/>",
        ["earbuds"] = "<rect x='160' y='300' width='280' height='170' rx='76' fill='{M}'/><path d='M160 360h280' stroke='{D}' stroke-width='5'/><circle cx='300' cy='410' r='9' fill='{A}'/><circle cx='228' cy='210' r='46' fill='{M}'/><rect x='212' y='210' width='32' height='92' rx='16' fill='{M}'/><circle cx='372' cy='210' r='46' fill='{M}'/><rect x='356' y='210' width='32' height='92' rx='16' fill='{M}'/>",
        ["speaker"] = "<rect x='195' y='120' width='210' height='360' rx='64' fill='{M}'/><g stroke='{D}' stroke-width='4' opacity='.55'><path d='M215 190h170M215 220h170M215 250h170M215 280h170M215 310h170M215 340h170M215 370h170M215 400h170'/></g><rect x='205' y='436' width='190' height='12' rx='6' fill='{A}'/>",
        ["microphone"] = "<rect x='230' y='100' width='140' height='230' rx='70' fill='{M}'/><path d='M232 180h136M232 210h136M232 240h136' stroke='{D}' stroke-width='5' opacity='.6'/><rect x='230' y='262' width='140' height='10' fill='{A}'/><path d='M190 240v30a110 110 0 0 0 220 0v-30' fill='none' stroke='{M}' stroke-width='18'/><path d='M300 380v80' stroke='{M}' stroke-width='22'/><rect x='200' y='455' width='200' height='26' rx='13' fill='{M}'/>",
        ["watch"] = "<rect x='240' y='80' width='120' height='440' rx='30' fill='{M}'/><rect x='200' y='190' width='200' height='220' rx='48' fill='{M}' stroke='{D}' stroke-width='5'/><rect x='218' y='208' width='164' height='184' rx='36' fill='#141613'/><path d='M240 300h22l12-34 18 70 18-92 18 78 12-22h24' fill='none' stroke='{A}' stroke-width='7'/>",
        ["camera"] = "<rect x='110' y='210' width='380' height='230' rx='26' fill='{M}'/><path d='M220 210l24-44h112l24 44z' fill='{M}'/><rect x='110' y='260' width='380' height='120' fill='#1B1D1B'/><circle cx='300' cy='325' r='92' fill='{M}'/><circle cx='300' cy='325' r='66' fill='#141613'/><circle cx='300' cy='325' r='30' fill='#3A3F3A'/><circle cx='445' cy='238' r='10' fill='{A}'/>",
        ["case"] = "<path d='M300 110c130 0 180 90 180 190s-60 190-180 190-180-90-180-190 50-190 180-190z' fill='{M}'/><path d='M300 130v340' stroke='{D}' stroke-width='6' stroke-dasharray='10 8'/><rect x='278' y='474' width='44' height='40' rx='8' fill='{A}'/>",
        ["lamp"] = "<path d='M150 300a150 130 0 0 1 300 0z' fill='{M}'/><rect x='288' y='300' width='24' height='150' fill='{M}'/><ellipse cx='300' cy='462' rx='96' ry='22' fill='{M}'/><rect x='170' y='300' width='260' height='9' fill='{A}'/>",
        ["vase"] = "<path d='M255 100h90c-18 50 40 70 34 125s-50 60-34 115 44 70 20 150H235c-24-80 36-95 20-150s-40-60-34-115 52-75 34-125z' fill='{M}'/><ellipse cx='300' cy='100' rx='45' ry='11' fill='{D}'/>",
        ["chair"] = "<path d='M190 110h220l-24 190H214z' fill='none' stroke='{M}' stroke-width='22'/><path d='M204 180h192M210 235h180' stroke='{M}' stroke-width='14'/><rect x='180' y='300' width='240' height='34' rx='17' fill='{M}'/><path d='M200 334l-24 160M400 334l24 160M240 334v130M360 334v130' stroke='{M}' stroke-width='18'/>",
        ["mug"] = "<rect x='170' y='180' width='220' height='260' rx='30' fill='{M}'/><path d='M390 230h30a60 60 0 0 1 0 130h-30' fill='none' stroke='{M}' stroke-width='28'/><ellipse cx='280' cy='184' rx='106' ry='18' fill='{D}'/><rect x='170' y='404' width='220' height='10' fill='{A}'/>",
        ["bag"] = "<path d='M215 240c0-130 170-130 170 0' fill='none' stroke='{M}' stroke-width='22'/><path d='M150 240h300l34 230a30 30 0 0 1-30 30H146a30 30 0 0 1-30-30z' fill='{M}'/><path d='M180 300c60 60 180 60 240 0' fill='none' stroke='{D}' stroke-width='5' opacity='.6'/><circle cx='300' cy='344' r='13' fill='{A}'/>",
        ["glasses"] = "<rect x='95' y='250' width='180' height='120' rx='46' fill='#20231F' stroke='{M}' stroke-width='16'/><rect x='325' y='250' width='180' height='120' rx='46' fill='#20231F' stroke='{M}' stroke-width='16'/><path d='M275 290q25-22 50 0' fill='none' stroke='{M}' stroke-width='16'/><path d='M130 285l50-14' stroke='{A}' stroke-width='7'/>",
        ["sneaker"] = "<path d='M90 400c0-60 10-120 20-150l70 20 60-60c60 70 130 110 230 125 40 8 50 35 50 65z' fill='{M}'/><path d='M84 400h440v22a26 26 0 0 1-26 26H110a26 26 0 0 1-26-26z' fill='#FFFFFF' stroke='{D}' stroke-width='4'/><path d='M250 250l-34 34M285 280l-34 34M322 302l-32 34' stroke='{D}' stroke-width='9'/><path d='M120 372h120' stroke='{A}' stroke-width='10'/>",
        ["jacket"] = "<path d='M220 110l80 50 80-50 110 70-30 150-50-16v190H190V314l-50 16-30-150z' fill='{M}'/><path d='M300 160v344' stroke='{D}' stroke-width='6'/><rect x='330' y='250' width='54' height='10' fill='{A}'/>",
        ["bottle"] = "<rect x='262' y='90' width='76' height='76' rx='12' fill='#20231F'/><rect x='210' y='176' width='180' height='320' rx='34' fill='{M}'/><rect x='236' y='280' width='128' height='110' fill='#FFFFFF' opacity='.75'/><rect x='236' y='372' width='128' height='10' fill='{A}'/>",
        ["lipstick"] = "<path d='M262 220v-70c0-30 76-60 76-60v130z' fill='{M}'/><rect x='250' y='220' width='100' height='70' fill='#D5D8DA'/><rect x='232' y='290' width='136' height='210' rx='12' fill='#20231F'/><rect x='232' y='310' width='136' height='9' fill='{A}'/>",
        ["jar"] = "<rect x='170' y='170' width='260' height='90' rx='22' fill='#20231F'/><rect x='150' y='260' width='300' height='200' rx='46' fill='{M}'/><rect x='200' y='330' width='200' height='60' fill='#FFFFFF' opacity='.7'/><rect x='200' y='380' width='200' height='9' fill='{A}'/>",
        ["dumbbell"] = "<rect x='200' y='282' width='200' height='36' fill='{M}'/><rect x='130' y='200' width='74' height='200' rx='20' fill='{M}'/><rect x='396' y='200' width='74' height='200' rx='20' fill='{M}'/><rect x='92' y='240' width='40' height='120' rx='14' fill='{D}'/><rect x='468' y='240' width='40' height='120' rx='14' fill='{D}'/><rect x='196' y='206' width='8' height='188' fill='{A}'/><rect x='396' y='206' width='8' height='188' fill='{A}'/>",
        ["mat"] = "<rect x='110' y='250' width='360' height='190' rx='14' fill='{M}'/><circle cx='470' cy='345' r='95' fill='{M}' stroke='{D}' stroke-width='5'/><circle cx='470' cy='345' r='62' fill='none' stroke='{D}' stroke-width='5'/><circle cx='470' cy='345' r='30' fill='none' stroke='{D}' stroke-width='5'/><rect x='180' y='250' width='14' height='190' fill='{A}'/>",
        ["flask"] = "<rect x='255' y='90' width='90' height='70' rx='14' fill='#20231F'/><path d='M225 200q0-40 30-40h90q30 0 30 40v270a36 36 0 0 1-36 36h-78a36 36 0 0 1-36-36z' fill='{M}'/><rect x='225' y='420' width='150' height='12' fill='{A}'/>",
        ["turntable"] = "<rect x='90' y='180' width='420' height='270' rx='20' fill='{M}'/><circle cx='250' cy='315' r='112' fill='#141613'/><circle cx='250' cy='315' r='76' fill='none' stroke='#3A3F3A' stroke-width='3'/><circle cx='250' cy='315' r='32' fill='{A}'/><path d='M440 215v110l-70 60' fill='none' stroke='{D}' stroke-width='12'/><circle cx='440' cy='215' r='20' fill='{D}'/>",
        ["palette"] = "<path d='M300 120c130 0 210 80 210 170 0 70-60 84-110 80-44-4-60 22-44 56 18 40-10 64-56 64-120 0-210-84-210-185s90-185 210-185z' fill='{M}'/><circle cx='220' cy='240' r='26' fill='#D97D32'/><circle cx='300' cy='200' r='26' fill='{A}'/><circle cx='390' cy='240' r='26' fill='#3B6FD4'/><circle cx='190' cy='330' r='26' fill='#C8402F'/>",
        ["guitar"] = "<path d='M290 60h36v220h-36z' fill='{D}'/><path d='M308 250c70 0 70 60 54 90 60 20 60 170-54 170s-114-150-54-170c-16-30-16-90 54-90z' fill='{M}'/><circle cx='308' cy='370' r='30' fill='#141613'/><rect x='272' y='446' width='72' height='12' fill='{A}'/>"
    };

    /// <summary>Квадратна картинка товару або категорії.</summary>
    public static string Product(string shape, string tone) => Wrap(600, 600, Fill(Shapes[shape], "g"), tone, "");

    /// <summary>Широкий банер: велика фігура праворуч, місце для тексту ліворуч.</summary>
    public static string Banner(string shape, string tone, int width = 1440, int height = 640)
    {
        var scale = height / 600.0 * 1.15;
        var x = (width - 600 * scale - 40).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        var s = scale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        return Wrap(width, height, $"<g transform='translate({x} -40) scale({s})'>{Fill(Shapes[shape], "g")}</g>", tone, "");
    }

    private static string Fill(string shape, string gradientId) =>
        shape.Replace("{M}", $"url(#{gradientId})").Replace("{D}", "#2B2E2B").Replace("{A}", Accent);

    private static string Wrap(int width, int height, string body, string tone, string extra)
    {
        var (light, dark) = Tones[tone];
        return $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {width} {height}' width='{width}' height='{height}'>" +
               "<defs>" +
               "<linearGradient id='bg' x1='0' y1='0' x2='1' y2='1'><stop offset='0' stop-color='#EFEFEA'/><stop offset='1' stop-color='#D9DAD4'/></linearGradient>" +
               $"<linearGradient id='g' gradientUnits='userSpaceOnUse' x1='100' y1='80' x2='500' y2='520'><stop offset='0' stop-color='{light}'/><stop offset='.45' stop-color='{dark}'/><stop offset='.6' stop-color='{light}'/><stop offset='1' stop-color='{dark}'/></linearGradient>" +
               $"</defs><rect width='{width}' height='{height}' fill='url(#bg)'/>{extra}{body}</svg>";
    }
}
