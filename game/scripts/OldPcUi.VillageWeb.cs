using Godot;
using System.Text;

namespace Urman.Godot;

public partial class OldPcUi
{
    // Private three-digit exchange inside the village website. Only local
    // articles and puzzles are linked; the archive stays on its existing gate.
    private static readonly (string Place,string Message)[] LineNotes =
    [
        ("Клуб","Автоответчик щёлкает. Кто-то зажимает микрофон ладонью. «Коля, если за занавесом зазвонит, подними. Там провод от старой сцены». На афише номер карандашом. 2, 1, 4."),
        ("Садовая","«С кем соединить? Ой. Простите, я уже тридцать лет как не работаю на станции. А привычка осталась. Давайте всё-таки попробую. К школе два коротких и семь длинных. Перед ними единица»."),
        ("Школа","Сначала слышно, как двигают парты. Потом детский голос диктует задачу. «Три мельника взяли по два мешка. Сколько мешков осталось, если все унесли домой?» На полях тетради написано «Мельница. Три цифры по порядку из условия и ответа»."),
        ("Мельница","«Новую книгу абонентов отнесли в переулок. А номер я знаю по старой. Восемь, ноль, восемь. Не переворачивайте, всё равно то же самое»."),
        ("Переулок","Шипение. «Мы у моста уронили в воду табличку с номером. Вы её с берега прочитать не пытайтесь, там всё задом наперёд». В воде видно 6 1 4."),
        ("Мост","«Перевозчик на том берегу трубку не берёт, пока у него пассажиры. Наберите после последнего рейса». На полях три отметки. Шесть утра, девять утра, два пополудни."),
        ("Дальний берег","«За лес звонить просто. Один раз себе, два раза соседу». На аппарате две кнопки. Под левой нацарапано «Я — 5», под правой — «Он — 3»."),
        ("За лесом","Шумит старая катушка. «Проверка соединения. Гөлсинә, скажи что-нибудь». — «Ты хлеб взял?» — «Это же на память, скажи что-нибудь красивое». Пауза. «Тогда так. Как хорошо, что я опять могу тебе позвонить и спросить, взял ли ты хлеб».")
    ];
    private static readonly string[] Extensions = ["001","214","127","320","808","416","692","533"];
    private OldPcPostFlight _webSign = null!;
    private HBoxContainer _exchange = null!;
    private LineEdit _number = null!;
    private int _connectedLine;

    private void BuildVillageWeb(Control parent)
    {
        _webSign=WebSign(parent,"АВЫЛ   /   ДОМАШНЯЯ СТРАНИЦА",false);
        _exchange=new HBoxContainer { Name="Exchange",Visible=false };
        parent.AddChild(_exchange);
        _number=new LineEdit { Name="Extension",PlaceholderText="Номер",MaxLength=3, CustomMinimumSize=new(128,0) };
        _exchange.AddChild(_number);
        _number.TextSubmitted+=_=>DialLine();
        DesktopButton(_exchange,"Call","Позвонить",DialLine);
        DesktopButton(_exchange,"Replay","Сначала",()=>{_connectedLine=0; ShowLineBook();});
        DesktopButton(_exchange,"Lines","Связист",()=>LaunchApplication("lines"));
    }

    private void DialLine()
    {
        PlayFoley("keyboard_key");
        int index=Array.IndexOf(Extensions,_number.Text.Trim());
        if(index<0 || index>0 && !HasMark("call."+(index-1)))
        {
            _browserStatus.Text="Короткие гудки. Перечитайте последнюю запись и наберите три цифры.";
            _number.SelectAll(); _number.GrabFocus();
            return;
        }
        _connectedLine=index;
        ShowLineBook();
    }

    private void ShowLineBook()
    {
        SetMark("call."+_connectedLine);
        _number.Clear();
        var entry=LineNotes[_connectedLine];
        string accent=_accessibility.HighContrast ? "ffe195" : "8d273b";
        var text=new StringBuilder();
        text.AppendLine($"[color=#{accent}][b]КНИГА ТЕЛЕФОНИСТКИ    /    {Extensions[_connectedLine]}    /    {entry.Place}[/b][/color]");
        text.AppendLine().AppendLine(entry.Message).AppendLine();
        text.AppendLine(_connectedLine==7 ? "Запись закончилась. Все восемь линий на связи." :
            "Угадайте номер следующего абонента по записи. Наберите три цифры над страницей.");
        text.AppendLine();
        for(int i=0;i<LineNotes.Length;i++)
            if(HasMark("call."+i)) text.Append($"[url=ext:{i}][u]{Extensions[i]}  {LineNotes[i].Place}[/u][/url]     ");
        _browserReader.Text=text.ToString();
        _browserReader.ScrollToLine(0);
        _browserStatus.Text=$"Станция Кара-Урман    •    На связи {Enumerable.Range(0,8).Count(i=>HasMark("call."+i))} из 8";
    }

    private void WebLink(string link)
    {
        if(link=="exchange")
        {
            _exchange.Show();
            _connectedLine=Enumerable.Range(0,8).LastOrDefault(i=>HasMark("call."+i));
            ShowLineBook();
            _number.GrabFocus();
        }
        else if(link.StartsWith("ext:",StringComparison.Ordinal) && int.TryParse(link[4..],out int i)
            && i>=0 && i<LineNotes.Length && HasMark("call."+i))
        {
            _connectedLine=i;
            ShowLineBook();
        }
        else if(link is "news" or "portal" or "neighbors" or "inbox" or "lines" or "avyl")
            LaunchShortcut(link=="inbox"?"mail":link);
        else ShowBrowserAddress(link);
    }

    private void SetWebTheme(string address)
    {
        _webSign.Night=address is "yalkyn" or "tatwiki";
        _webSign.Title=address switch
        {
            "yalkyn"=>"ЯЛКЫН   /   ЛЮДИ РЯДОМ", "tatwiki"=>"ТАТ.ВИКИ   /   АРХИВ",
            "village"=>"КАРА-УРМАН   /   НАШ САЙТ", "mail"=>"ПОЧТА   /   АРХИВ",
            _=>"АВЫЛ   /   ИЗБРАННОЕ"
        };
        _webSign.Show();
        _webSign.QueueRedraw();
    }
}
