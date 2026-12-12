using Godot;
using System.Text;

namespace Urman.Godot;

public partial class OldPcUi
{
    private static readonly (string Address, string Name, string Icon, string Description)[] SavedSites =
    [
        ("vakyt.local", "Вакыт Online", "news", "Новости района и репортажи А. Хуннова"),
        ("tatwiki", "Тат.Вики", "portal", "Энциклопедия мест, людей и вещей"),
        ("yalkyn", "Ялкын", "neighbors", "Соседи, сообщества и личные сообщения"),
        ("mail", "Почта", "mail", "Входящие, отправленные и черновики"),
        ("village", "Кара-Урман", "tulip", "Сайт авыла и книга телефонистки")
    ];
    private readonly List<string> _journalLinks = [];
    private HFlowContainer _favorites = null!;
    private ScrollContainer _homeScroll = null!;
    private readonly Dictionary<string, (int Offset, string Filter)> _webPositions = new();

    private int BrowserScroll() => _portalSite.Visible ? (int)_portalPage.GetVScrollBar().Value
        : _neighborPage.Visible ? _neighborScroll.ScrollVertical
        : _socialScroll.Visible ? _socialScroll.ScrollVertical
        : _homeScroll.Visible ? _homeScroll.ScrollVertical
        : (int)_browserReader.GetVScrollBar().Value;

    private void ApplyBrowserStyle()
    {
        bool high = _accessibility.HighContrast;
        float scale = (float)_accessibility.TextScale;
        var address = _browserHistoryAddress;
        string host = address == null ? "" : DisplayBrowserAddress(address).Split('/')[0];
        var current = SavedSites.FirstOrDefault(x => DisplayBrowserAddress(x.Address) == host);
        var title = address switch
        {
            null => "Страница недоступна", "home" => "Избранное Мансура", "about:history" => "Журнал",
            _ => current.Name ?? "Архив"
        };
        _windows["browser"].Title.Text = title + "   —   Интернет";
        _browserBack.Disabled = _desktop.BrowserIndex < (address == null ? 0 : 1);
        _browserForward.Disabled = _desktop.BrowserIndex >= _desktop.BrowserHistory.Count - 1;
        _browserBack.TooltipText = "Назад  (Alt + ←)";
        _browserForward.TooltipText = "Вперёд  (Alt + →)";
        _browserAddress.TooltipText = "Адрес  (Ctrl + L)";
        _browserStatus.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        _browserStatus.AddThemeFontSizeOverride("font_size", (int)(15 * scale));
        _browserAddress.AddThemeFontSizeOverride("font_size", (int)(19 * scale));
        _browserAddress.AddThemeStyleboxOverride("normal", DesktopStyle(high ? "0c1826" : "ffffff", "7194b7", 1, 5));
        foreach (var node in _favorites.GetChildren().Concat(_browserAddress.GetParent().GetChildren()))
        {
            if (node is Label label)
            {
                label.AddThemeFontSizeOverride("font_size", (int)(18 * scale));
                label.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
            }
            if (node is not Button button) continue;
            bool bookmark = button.GetParent() == _favorites;
            bool icon = button.HasMeta("site");
            bool active = icon ? button.GetMeta("site").AsString() == current.Address
                : button.Name == "History" && address == "about:history";
            button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            button.AddThemeFontSizeOverride("font_size", (int)((bookmark ? 18 : 19) * scale));
            if (!bookmark) continue;
            var normal = DesktopStyle(high ? "101e32" : active ? "cee4fa" : "00000000",
                high ? "ffffff" : active ? "6594bc" : "00000000", 1, 5);
            var hover = DesktopStyle(high ? "264268" : "ffe8b5", "c1903a", 1, 5);
            var pressed = DesktopStyle(high ? "264268" : "bad7f4", "678cba", 1, 5);
            if (icon) normal.ContentMarginLeft = hover.ContentMarginLeft = pressed.ContentMarginLeft = 32;
            button.AddThemeStyleboxOverride("normal", normal);
            button.AddThemeStyleboxOverride("hover", hover);
            button.AddThemeStyleboxOverride("pressed", pressed);
        }
        var edge = high ? "ffffff" : host switch
        {
            "tatwiki.local" => "26716c", "mail.local" => "4787ba",
            "kara-urman.local" => "749447", _ => "a0b5c8"
        };
        _browserReader.AddThemeStyleboxOverride("normal", DesktopStyle(high ? "0b1725" : "ffffff", edge, 1, 20));
        _browserReader.AddThemeConstantOverride("line_separation", 5);
        _browserTitle.AddThemeStyleboxOverride("normal", DesktopStyle(high ? "142d43" : edge, edge, 0, 9));
        _browserTitle.AddThemeColorOverride("font_color", high || host == "tatwiki.local" ? Colors.White : new Color("102133"));
    }

    private void RenderHome()
    {
        ClearNeighborChildren(_homeScroll);
        _homeScroll.ScrollVertical = 0;
        var high = _accessibility.HighContrast;
        var scale = (float)_accessibility.TextScale;
        var ink = high ? Colors.White : new Color("203852");
        var link = high ? new Color("8bddff") : new Color("064f9e");
        var paper = high ? "0d1926" : "ffffff";
        var edge = high ? "96bbdb" : "adc4dd";
        _homeScroll.AddThemeStyleboxOverride("panel", DesktopStyle(paper, edge, 1, 0));
        var columns = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _homeScroll.AddChild(columns);
        columns.AddThemeConstantOverride("separation", 1);

        VBoxContainer Column(string title, string background, string band, float ratio)
        {
            var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = ratio };
            panel.AddThemeStyleboxOverride("panel", DesktopStyle(high ? paper : background, edge, 0, 0));
            columns.AddChild(panel);
            var content = new VBoxContainer();
            content.AddThemeConstantOverride("separation", 0);
            panel.AddChild(content);
            var heading = new Label { Text = title, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            heading.AddThemeStyleboxOverride("normal", DesktopStyle(high ? "123250" : band, edge, 0, 13));
            heading.AddThemeColorOverride("font_color", Colors.White);
            heading.AddThemeFontSizeOverride("font_size", (int)(23 * scale));
            content.AddChild(heading);
            return content;
        }

        void Link(Node parent, string title, string route, int font, int margin)
        {
            var button = DesktopButton(parent, "Bookmark" + parent.GetChildCount(), title, () => ShowBrowserAddress(route));
            button.TooltipText = DisplayBrowserAddress(route);
            button.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            button.Alignment = HorizontalAlignment.Left;
            button.AddThemeFontSizeOverride("font_size", (int)(font * scale));
            button.AddThemeStyleboxOverride("normal", DesktopStyle("00000000", edge, 0, margin));
            foreach (var state in new[] { "hover", "pressed" })
                button.AddThemeStyleboxOverride(state, DesktopStyle(high ? "243c55" : "ffedbf", edge, 0, margin));
            foreach (var color in new[] { "font_color", "font_focus_color", "font_hover_color", "font_pressed_color" })
                button.AddThemeColorOverride(color, link);
        }

        var directory = Column("Избранное Мансура", paper, "225da1", 1.25f);
        foreach (var site in SavedSites)
        {
            var row = new PanelContainer();
            var border = DesktopStyle(paper, edge, 0, 12);
            border.BorderWidthBottom = 1;
            border.ContentMarginTop = border.ContentMarginBottom = 18;
            row.AddThemeStyleboxOverride("panel", border);
            directory.AddChild(row);
            var line = new HBoxContainer();
            row.AddChild(line);
            line.AddThemeConstantOverride("separation", 12);
            var icon = new Button { Flat = true, CustomMinimumSize = new(46,46),
                MouseDefaultCursorShape = Control.CursorShape.PointingHand, TooltipText = site.Name,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, FocusMode = Control.FocusModeEnum.None };
            line.AddChild(icon);
            var glyph = new OldPcDesktopIcon { Kind = site.Icon };
            icon.AddChild(glyph);
            glyph.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            icon.Pressed += () => ShowBrowserAddress(site.Address);
            var details = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            line.AddChild(details);
            details.AddThemeConstantOverride("separation", 0);
            Link(details, site.Name, site.Address, 22, 0);
            var note = new Label { Text = site.Description, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            note.AddThemeColorOverride("font_color", ink);
            note.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
            note.AddThemeFontSizeOverride("font_size", (int)(19 * scale));
            details.AddChild(note);
        }
        var extra = Column("Почитать вечером", "eef5fd", "344c70", 1);
        var feature = PortalArchive.Single(x => x.Id == "levant");
        var preview = new TextureButton { TextureNormal = TravelPhoto(feature), IgnoreTextureSize = true,
            StretchMode = TextureButton.StretchModeEnum.KeepAspectCovered, CustomMinimumSize = new(0, 200 * scale),
            MouseDefaultCursorShape = Control.CursorShape.PointingHand, TooltipText = feature.Title };
        extra.AddChild(preview);
        void SizePreview() => preview.CustomMinimumSize = new(0, Math.Max(170, extra.Size.X * .64f));
        extra.Resized += SizePreview;
        SizePreview();
        preview.Pressed += () => PortalGo(feature.Id);
        Link(extra, feature.Title, PortalAddress(feature.Id), 21, 12);
        Link(extra, "А. Хуннов   /   Все репортажи", PortalAddress("east"), 17, 10);
        Link(extra, "Тат.Вики   /   Книга с чистым хвостом", PortalAddress("ledger"), 17, 10);
        if (_bridge is { } bridge)
            foreach (var doc in bridge.OldPcDocuments.Where(x => x.SearchTerms.Contains("site:home")
                         && bridge.IsOldPcDocumentAccessible(x.Id)))
                Link(extra, doc.Title, "doc:" + doc.Id, 17, 10);
    }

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
        if (link.StartsWith("visit:", StringComparison.Ordinal) && int.TryParse(link[6..], out int slot)
            && _browserHistoryAddress == "about:history" && slot >= 0 && slot < _journalLinks.Count)
            ShowBrowserAddress(_journalLinks[slot]);
        else if(link.StartsWith("ext:",StringComparison.Ordinal) && int.TryParse(link[4..],out int i)
            && i>=0 && i<LineNotes.Length && HasMark("call."+i))
        {
            _connectedLine=i;
            ShowLineBook();
        }
        else ShowBrowserAddress(link);
    }

    private void ShowVillageBanner()
    {
        _webSign.Title = "КАРА-УРМАН   /   НАШ САЙТ";
        _webSign.CustomMinimumSize = new(0,96);
        _webSign.Show();
        _webSign.QueueRedraw();
    }
}
