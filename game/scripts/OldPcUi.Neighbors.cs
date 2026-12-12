using Godot;

namespace Urman.Godot;

public partial class OldPcUi
{
    // Private desktop fiction. No host mail, network or story knowledge is written.
    private enum Shelf { Inbox, Sent, Drafts, Wall, Private, Stars, Archive }

    private sealed record Letter(string Id, Shelf Folder, string Date, string Author, string Subject,
        string Text, string[]? Comments = null, string? Related = null);

    private static readonly Letter[] Correspondence =
    [
        new("air", Shelf.Inbox, "18 фев  00:01", "Районное радио", "Ваш заказ на субботу",
            "Мансур, добрый вечер! Подняла журнал. Всё верно, заказывали вы, а вот голос на плёнке женский. Говорит, что вы рядом и к телефону вас не подтащишь. Вы извините, уже третий раз перематываю, смешно до слёз.\n\nПосылаю вам кусочек до песни. Архив запаролен, как вы просили. Четыре цифры вашей вечерней волны без точки. Вы сами мне их на конверте написали.\n\nЛюция, музыкальная редакция", Related: "request"),
        new("tires", Shelf.Inbox, "17 фев  19:26", "Ринат", "Re: два диска",
            "Мансур абый, я про колёса! Мне на Ниву надо два железных диска. А вы мне зачем принесли «Песни за рулём»?\n\nВторой, правда, пока оставлю, если можно. На нём у меня отец в зале кашляет. Я где-то на восьмой минуте услышал. Дайте до воскресенья переписать.", Related: "mic"),
        new("undelivered", Shelf.Inbox, "17 фев  06:12", "Служба доставки", "Письмо не доставлено",
            "Адресат «конечная» не найден.\nПопытка 5 из 5. Повторная доставка отменена.\n\nИсходное сообщение\nОт кого — Мансур\nКому — конечная\nТема — доедет?\n\nЖёлтая сумка, там банки в полотенце. Не кладите сверху тяжёлое. По той стороне кто-нибудь встретит?\n\nОтвет узла получателя\n«Уже встретили. В следующий раз кладите крышки отдельно».", Related: "stop"),
        new("repair", Shelf.Inbox, "16 фев  10:34", "Мастерская у рынка", "Монитор можно забирать",
            "Готово. За диагностику денег не берём. Картинка вытягивалась оттого, что вы в настройках нажали «Бочка». На корпусе слева подклеили ножку. Бумажку под ней не выкинули, там с обратной стороны телефон.\n\nЗабирайте вдвоём. Мы открыты и в воскресенье, если у ворот стоит белая машина."),
        new("crop", Shelf.Inbox, "15 фев  21:51", "Алсу", "Про ваши огурцы",
            "Мансур абый, это Алсу. Ваш файл открылся, все шесть страниц. Внизу каждой страницы вместо номера написано «огурцы». У вас так и было задумано?\n\nИ ещё, у вас там урожайность с куста в рублях. Сейчас могу поправить. Пока принтер не прогрелся, у нас минут десять.", Related: "cropanswer"),
        new("seed", Shelf.Inbox, "12 фев  09:11", "Клуб садоводов", "Обмен семенами отменён",
            "У кого на пакетике написано «низкий ранний», перезвоните Фәридә. Перепутали два ящика. Один сорт вырастает выше человека.\n\nДополнение от председателя. Обмен всё-таки будет, но теперь по приметам. Приносите фото помидора в руке. На фоне ведра непонятно, какое у вас ведро.", Related: "seedling"),
        new("clock", Shelf.Inbox, "11 фев  23:59", "Ялкын", "Вас отметили на записи",
            "Пользователь «последний ряд» отметил вас на аудиозаписи «Зал перед началом».\nМетка 00:00–00:00.\n\nПодпись к отметке\n«Вот здесь вы ещё не вошли. Дверь слева, если слушать в наушниках».\n\nЗапись удалена владельцем. Фрагмент письма сохранён локально.", Related: "mic"),
        new("request", Shelf.Sent, "17 фев  22:46", "Районному радио", "Не в эфир",
            "Люция, тут такое дело. Вы когда концерт по заявкам ставили, до песни женщина звонила. Сначала сказала, что для мужа, потом долго не могла решить, какую. Я тогда как раз антенну на окно переставлял, прозевал начало.\n\nЕсли у вас осталось, пришлите мне разговор. Песня у меня есть. Только, пожалуйста, по радио второй раз крутить не надо.\n\nМансур", Related: "air"),
        new("cropanswer", Shelf.Sent, "15 фев  21:55", "Алсу", "Re: Про ваши огурцы",
            "Низ не трогай. Когда листы на пол падают, сразу знаю, в какую стопку. А рубли остались от коммуналки. Смени на штуки.\n\nЕсли ещё не поздно, пятую страницу не печатай. Там Гөлсинә пасьянс раскладывала, я случайно сфотографировал экран.", Related: "crop"),
        new("cassette", Shelf.Sent, "10 фев  16:03", "Фәридә", "На школьный вечер",
            "У синей кассеты не заклеивайте дырки, запишете сверху. На первой стороне концерт, на второй полчаса как люди расходятся. Первую можете брать целиком. Вторую мне оставьте. Там пока пальто ищут, по голосам весь класс соберёшь.", Related: "mic"),
        new("evening", Shelf.Drafts, "без даты", "Айдару", "Когда приедешь",
            "Внук, купи по дороге батарейку круглую в компьютер. Он у меня всякий раз с января начинает.\n\nХотел ещё написать, что ночью тут в комнате часы тикают. Ты их в детстве просил вынести. Я их так и не повесил обратно, а тикают.\n\nЛадно. Не забудь батарейку."),
        new("list", Shelf.Drafts, "09 фев  07:10", "Себе", "К рынку",
            "Две луковицы для плова\nШнур к чайнику (взять старый)\nКрышки 20 штук\nСпросить у продавца имя. Третий год здороваюсь «здорово».\n\nДописал. Его тоже Мансур зовут."),
        new("mic", Shelf.Wall, "17 фев  20:18", "Фәридә", "У кого сохранился концерт?",
            "Мне нужен самый конец, где уже свет включили. У нас на кассете после аплодисментов сразу прогноз погоды. А там мальчишка к микрофону подбежал и что-то очень важное всему залу объявил. Хочу ему на юбилей поставить.",
            ["Ринат|«Чья шестёрка, сдайте назад». Это был я. Можно мне на юбилей без этого?",
             "Алсу|У меня другое. «Бабушка, я тебя вижу». И так три раза.",
             "последний ряд|Это одна и та же кассета. Если у вас моно, один из них молчит.",
             "Ринат|Тогда понятно, почему бабушка назад сдала."], "cassette"),
        new("stop", Shelf.Wall, "17 фев  06:20", "Наш авыл", "Утренний автобус",
            "Кто едет первым рейсом, сфотографируйте, пожалуйста, расписание изнутри. Снаружи листок промок, на нём теперь только суббота.",
            ["Алсу|Водитель говорит, до апреля по старому.",
             "Ринат|У меня на снимке конечная прямо посередине маршрута.",
             "Мансур|Переверни. Через стекло снял.",
             "Ринат|Мансур абый, середина от этого где будет?"], "undelivered"),
        new("dial", Shelf.Wall, "16 фев  19:48", "Мансур", "Как у вас радио берёт?",
            "Казань днём на 68,03 чисто. А к вечеру перехожу на 66,44, антенну на окно, и без десяти восемь как отрезало. Сегодня вместо музыки кто-то долго-долго двигал стул.",
            ["Гөлсинә|Это я двигала. От окна сквозит.",
             "Фәридә|А у меня на кухне тоже стул двигали. Вы хоть войлок на ножки прибейте.",
             "Мансур|Прибил. Завтра послушайте."], "air"),
        new("ladder", Shelf.Wall, "15 фев  18:07", "Алсу", "Лестница нашлась",
            "Кто вчера был в клубе и помогал вешать шторы, спасибо! Стремянку искать больше не нужно. За шторами и стояла.",
            ["Фәридә|А кто снял часы?",
             "Алсу|Секунду.",
             "Алсу|Тоже там."]),
        new("seedling", Shelf.Wall, "14 фев  09:14", "Гөлсинә", "Рассада на обмен",
            "У меня помидор взошёл в стаканчике из-под сметаны. Крупный, красный, семян мало. Кому надо, подойдите с баночкой.",
            ["Мансур|Гөлсинә, он ещё зелёный, я сейчас смотрел.",
             "Гөлсинә|Мансур, я про то, какой он будет. Воду из поддона слей.",
             "Мансур|Слил."], "seed"),
        new("racing", Shelf.Wall, "13 фев  22:40", "Ринат", "Таблица рекордов",
            "Пока я менял колесо, Мансур абый три раза проехал всю деревню на компьютере. На повороте у магазина отпускает газ, говорит, тут дети бегают.",
            ["Мансур|Там ещё и яма.",
             "Ринат|В игре нет ямы.",
             "Мансур|А нога помнит."]),
        new("bench", Shelf.Wall, "12 фев  17:05", "последний ряд", "Свободно?",
            "Если вы пришли на концерт вдвоём и сели на места семь и девять, кому вы оставляли восьмое?",
            ["Фәридә|Восьмого кресла давно нет. В проходе удобнее вставать.",
             "последний ряд|А, спасибо. Тогда пальто я ваше держу."], "ticket"),
        new("ticket", Shelf.Private, "18 фев  00:00", "последний ряд", "Вы ещё тут?",
            "23:58   Мансур, вы ещё тут?\n23:59   Я досидел. Пальто разобрали, одно осталось.\n00:00   В кармане два билетика на один и тот же стул.\n00:00   Один ваш.\n00:00   На втором написано «когда станешь старше».", Related: "bench"),
        new("dot", Shelf.Private, "16 фев  19:52", "Алсу", "Проверка связи",
            "19:49   Мансур, вижу от вас семь пустых сообщений. Всё хорошо?\n19:50   Вы — Это не я. Кот.\n19:50   А как он каждый раз попадает в «Отправить»?\n19:51   Вы — Отправить я сам нажимаю. Думал, он там что-то написал."),
        new("time", Shelf.Private, "11 фев  07:17", "Мансур", "Переслано самому себе",
            "07:15   Вы — Мансур, положи очки в футляр.\n07:16   Мансур — Поздно. Ты в них сидишь.\n07:17   Вы — Гөлсинә, выйди с моего компьютера.\n07:17   Мансур — Я в магазине. Купи хлеба."),
        new("tape", Shelf.Private, "10 фев  16:31", "Фәридә", "По вторникам",
            "16:23   Я вторую сторону послушала. У меня там папа говорит «ну всё, пошли».\n16:28   Вы — Хочешь, отдельно перепишу?\n16:31   Нет, пожалуйста, вместе со всеми. Я раньше всё думала, как он один меня нашёл в такой толпе. А теперь слышно, как люди друг другу передают, что я у сцены.", Related: "cassette")
    ];

    private VBoxContainer _neighborPage = null!;
    private ScrollContainer _neighborScroll = null!;
    private VBoxContainer _neighborRows = null!;
    private Shelf _shelf;
    private bool _inMail;
    private string _neighborQuery = "";
    private Letter? _reading;
    private void BuildNeighbors(Control parent)
    {
        _neighborPage = new VBoxContainer { Name = "Neighbors", Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        parent.AddChild(_neighborPage);
    }

    private static string ShelfAddress(bool mail, Shelf shelf) => shelf == Shelf.Inbox ? "mail"
        : (mail ? "mail.local/" : "yalkyn.local/") + shelf.ToString().ToLowerInvariant();

    private bool TryShowNeighbors(string address, int scroll, string query)
    {
        bool mail = address == "mail" || address.StartsWith("mail.local/", StringComparison.Ordinal);
        if (!mail && !address.StartsWith("yalkyn.local/", StringComparison.Ordinal)) return false;
        var letter = Correspondence.FirstOrDefault(x => IsMail(x) == mail && LetterAddress(x) == address);
        var folder = letter?.Folder ?? Enum.GetValues<Shelf>().FirstOrDefault(x => ShelfAddress(mail, x) == address);
        if (letter == null && (ShelfAddress(mail, folder) != address
            || folder is not (Shelf.Archive or Shelf.Stars) && mail != (folder is Shelf.Inbox or Shelf.Sent or Shelf.Drafts))) return false;
        _reading = letter;
        _inMail = mail;
        _shelf = folder;
        _neighborQuery = query;
        if (letter != null) SetMark("read." + letter.Id);
        _neighborPage.Show();
        RenderNeighbors(scroll);
        return true;
    }

    private bool HasMark(string key) => _desktop.NeighborMarks.Contains(key);

    private void SetMark(string key, bool enabled = true)
    {
        if (enabled == HasMark(key)) return;
        if (enabled)
        {
            if (_desktop.NeighborMarks.Count >= 128) return;
            _desktop.NeighborMarks.Add(key);
        }
        else _desktop.NeighborMarks.Remove(key);
        MarkDesktopChanged();
    }

    private static bool IsMail(Letter letter) => letter.Folder is Shelf.Inbox or Shelf.Sent or Shelf.Drafts;

    private static string LetterAddress(Letter letter) =>
        (IsMail(letter) ? "mail.local/letter/" : "yalkyn.local/post/") + letter.Id;

    private void ReadLetter(Letter letter) => ShowBrowserAddress(LetterAddress(letter));

    private void NeighborBack()
    {
        if (_desktop.BrowserIndex > 0) BrowseHistory(-1);
        else ShowBrowserAddress(ShelfAddress(_inMail, _shelf));
    }

    private static void ClearNeighborChildren(Node parent)
    {
        foreach (var child in parent.GetChildren()) { parent.RemoveChild(child); child.QueueFree(); }
    }

    private static Label NeighborLabel(Node parent, string text, string role = "body")
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        label.SetMeta("role", role);
        parent.AddChild(label);
        return label;
    }

    private Button NeighborButton(Node parent, string text, Action action, string role = "link")
    {
        var button = new Button { Text = text, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            Alignment = HorizontalAlignment.Left };
        button.SetMeta("role", role);
        if (parent is VBoxContainer)
        {
            button.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }
        parent.AddChild(button);
        button.Pressed += () => { PlayFoley("ui_click"); action(); };
        return button;
    }

    private static VBoxContainer NeighborPaper(Node parent, string role)
    {
        var paper = new PanelContainer();
        paper.SetMeta("role", role);
        parent.AddChild(paper);
        var body = new VBoxContainer();
        paper.AddChild(body);
        return body;
    }

    private void RenderNeighbors(int scroll = 0)
    {
        ClearNeighborChildren(_neighborPage);
        var mast = NeighborPaper(_neighborPage, "brand");
        var top = new HFlowContainer();
        var unread = Correspondence.Count(x => x.Folder == (_inMail ? Shelf.Inbox : Shelf.Private) && !HasMark("read." + x.Id));
        string suffix = unread == 0 ? "" : $" ({unread})";
        mast.AddChild(top);
        if (_inMail)
        {
            NeighborButton(top, "Почта Мансура", () => ShowBrowserAddress("mail"), "current");
            NeighborButton(top, "Входящие" + suffix, () => ShowBrowserAddress("mail"), "tab");
            NeighborButton(top, "Отправленные", () => ShowBrowserAddress("mail.local/sent"), "tab");
            NeighborButton(top, "Черновики", () => ShowBrowserAddress("mail.local/drafts"), "tab");
        }
        else
        {
            NeighborButton(top, "ЯЛКЫН", () => ShowBrowserAddress("yalkyn"), "current");
            NeighborButton(top, "Стена", () => ShowBrowserAddress("yalkyn.local/wall"), "tab");
            NeighborButton(top, "Личные" + suffix, () => ShowBrowserAddress("yalkyn.local/private"), "tab");
            NeighborButton(top, "Люди и группы", () => ShowBrowserAddress("yalkyn"), "tab");
        }
        if (_reading != null) NeighborButton(top, "← Назад", NeighborBack, "tab");

        _neighborScroll = new ScrollContainer { Name = "Letters", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, FollowFocus = true };
        _neighborPage.AddChild(_neighborScroll);
        _neighborRows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _neighborScroll.AddChild(_neighborRows);
        if (_reading is { } letter) RenderLetter(letter);
        else RenderNeighborIndex();
        ApplyNeighborPresentation();
        _neighborScroll.SetDeferred("scroll_vertical", scroll);
    }

    private void RenderNeighborIndex()
    {
        var head = NeighborPaper(_neighborRows, "header");
        NeighborLabel(head, _shelf switch {
            Shelf.Inbox => "Входящие", Shelf.Sent => "Отправленные", Shelf.Drafts => "Черновики",
            Shelf.Wall => "Кара-Урман   /   Стена", Shelf.Private => "Личные сообщения",
            Shelf.Archive => "Архив", _ => "Избранное"
        }, "heading");
        var folders = new HFlowContainer();
        head.AddChild(folders);
        void Folder(Shelf shelf, string name)
        {
            NeighborButton(folders, name, () => ShowBrowserAddress(ShelfAddress(_inMail, shelf)), _shelf == shelf ? "selected" : "link");
        }

        Folder(Shelf.Stars, "Избранное");
        Folder(Shelf.Archive, _inMail ? "Старая почта" : "Страницы");

        if (_shelf == Shelf.Archive)
        {
            if (_bridge is not { } bridge) return;
            var count = 0;
            foreach (var doc in bridge.OldPcDocuments.Where(x => x.SearchTerms.Contains(_inMail ? "site:mail" : "site:yalkyn")
                         && bridge.IsOldPcDocumentAccessible(x.Id)))
            {
                NeighborButton(_neighborRows, doc.Title, () => NavigateBrowser("doc:" + doc.Id), "row");
                count++;
            }
            if (count == 0) NeighborLabel(_neighborRows, "В этой папке пока пусто.");
            return;
        }

        var search = new LineEdit { Text = _neighborQuery, PlaceholderText = _inMail ? "Поиск в письмах" : "Поиск в записях и личных сообщениях", MaxLength = 100,
            ClearButtonEnabled = true };
        head.AddChild(search);
        var results = new VBoxContainer();
        if (_inMail) results.AddThemeConstantOverride("separation", 0);
        _neighborRows.AddChild(results);
        void Filter(string query)
        {
            _neighborQuery = query;
            ClearNeighborChildren(results);
            var term = query.Trim();
            foreach (var item in Correspondence.Where(x => IsMail(x) == _inMail))
            {
                if (term.Length > 0)
                {
                    if (!$"{item.Author} {item.Subject} {item.Text} {string.Join(" ", item.Comments ?? [])}"
                        .Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
                }
                else if (_shelf == Shelf.Stars ? !HasMark("star." + item.Id) : item.Folder != _shelf) continue;
                if (_inMail)
                {
                    if (results.GetChildCount() == 0) MailRow(results, null);
                    MailRow(results, item);
                    continue;
                }
                var row = NeighborPaper(results, item.Folder == Shelf.Wall ? "post" : "paper");
                var layout = new HBoxContainer();
                row.AddChild(layout);
                layout.AddThemeConstantOverride("separation",14);
                var kind = item.Id switch
                {
                    "racing" or "tires" => "avyl", "mic" or "cassette" or "dial" or "air" => "player",
                    "ladder" or "dot" or "clock" => "pictures", "undelivered" => "lines",
                    "crop" or "seed" or "seedling" => "tulip", "repair" => "files",
                    _ => _inMail ? "mail" : "person"
                };
                layout.AddChild(new OldPcDesktopIcon { Kind=kind, CustomMinimumSize=new(48,48),
                    SizeFlagsVertical=Control.SizeFlags.ShrinkBegin });
                row = new VBoxContainer { SizeFlagsHorizontal=Control.SizeFlags.ExpandFill };
                layout.AddChild(row);
                var unread = !HasMark("read." + item.Id) && (item.Folder is Shelf.Inbox or Shelf.Private);
                var marker = HasMark("star." + item.Id) ? "★  " : unread ? "●  " : "";
                NeighborLabel(row, $"{marker}{item.Author}    ·    {item.Date}", unread ? "unread" : "byline");
                NeighborButton(row, item.Subject, () => ReadLetter(item), "row");
                if (item.Folder != Shelf.Wall) continue;
                NeighborLabel(row, item.Text);
                NeighborButton(row, $"Комментарии ({item.Comments?.Length ?? 0})", () => ReadLetter(item));
            }
            if (results.GetChildCount() == 0) NeighborLabel(results,
                term.Length > 0 ? "Совпадений нет." : "Откройте запись и добавьте её в избранное.");
        }
        search.TextChanged += query => { Filter(query); ApplyNeighborPresentation(); };
        Filter(_neighborQuery);
    }

    private void MailRow(VBoxContainer parent, Letter? item)
    {
        bool unread = item?.Folder == Shelf.Inbox && !HasMark("read." + item.Id);
        var row = NeighborPaper(parent, item == null ? "columns" : unread ? "fresh" : "letter");
        var line = new HBoxContainer();
        row.AddChild(line);
        string marker = item == null ? "" : HasMark("star." + item.Id) ? "★  " : unread ? "●  " : "";
        var sender = NeighborLabel(line, marker + (item?.Author ??
            (_shelf is Shelf.Drafts or Shelf.Sent ? "Кому" : "От кого")), unread ? "unread" : "body");
        sender.SizeFlagsStretchRatio = .8f;
        if (item == null) NeighborLabel(line, "Тема");
        else
        {
            var subject = NeighborButton(line, item.Subject, () => ReadLetter(item), "row");
            subject.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            subject.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }
        var date = NeighborLabel(line, item?.Date ?? "Дата", "byline");
        date.SizeFlagsStretchRatio = .4f;
        date.HorizontalAlignment = HorizontalAlignment.Right;
    }

    private void RenderLetter(Letter letter)
    {
        var header = NeighborPaper(_neighborRows, "header");
        NeighborLabel(header, letter.Subject, "heading");
        var prefix = letter.Folder is Shelf.Sent or Shelf.Drafts ? "Кому — " : "";
        NeighborByline(header, letter.Author, $"{prefix}{letter.Author}    ·    {letter.Date}");
        var key = "star." + letter.Id;
        string StarTitle() => HasMark(key) ? "Убрать из избранного" : "В избранное";
        var star = NeighborButton(header, StarTitle(), () => SetMark(key, !HasMark(key)));
        star.Pressed += () => star.Text = StarTitle();

        NeighborLabel(NeighborPaper(_neighborRows, "paper"), letter.Text);
        foreach (var comment in letter.Comments ?? [])
        {
            var split = comment.Split('|', 2);
            var reply = NeighborPaper(_neighborRows, "reply");
            NeighborByline(reply, split[0], split[0]);
            NeighborLabel(reply, split[1]);
        }
        RenderAttachments(letter.Id);
        if (letter.Id == "air") RenderRadioArchive();
        if (letter.Id == "ticket") RenderBackRow();
        if (Correspondence.FirstOrDefault(x => x.Id == letter.Related) is { } other)
            NeighborButton(_neighborRows, $"{(IsMail(other) ? "Почта" : "Ялкын")}   /   {other.Subject}  →",
                () => ReadLetter(other), "row");
        NeighborButton(_neighborRows, "← Назад", NeighborBack);
    }

    private void RenderAttachments(string id)
    {
        void Site(string page, string caption) => NeighborButton(_neighborRows, caption, () =>
        {
            PortalGo(page);
        }, "row");
        void Sound(int track) => NeighborButton(_neighborRows, "Послушать   /   "+TapeSongs[track].Name, () =>
        {
            LaunchApplication("player");
            PlayTape(track);
        }, "row");
        switch (id)
        {
            case "undelivered":
                Site("bus","Вакыт Online   /   Остановка по требованию");
                NeighborButton(_neighborRows,"Проверить линию   /   Связист",()=>LaunchApplication("lines"),"row");
                break;
            case "racing":
                var times = _desktop.AvylRecords;
                var table = NeighborPaper(_neighborRows, "reply");
                NeighborLabel(table, "Кубок Рината   /   Три круга", "heading");
                var names = OldPcAvyl.Routes;
                var goals = new[]{ 130000, 125000, 120000 };
                for (int i=0; i<3; i++)
                {
                    var mine = times[i]==0 ? "—" : $"{times[i]/1000f:0.00} с";
                    var verdict = times[i]>0 && times[i]<=goals[i] ? "   ✓" : "";
                    NeighborLabel(table,$"{names[i]}    /    Ринат {goals[i]/1000} с    /    Вы {mine}{verdict}");
                }
                if (times.Zip(goals).All(pair => pair.First > 0 && pair.First <= pair.Second))
                    NeighborLabel(table,"Ринат — Ну всё. Пойду откручу руль. Завтра в клубе награждение, кто займёт первое место, тот меня домой и повезёт.");
                NeighborButton(table, "За руль   /   Авыл 4×4", () => LaunchApplication("avyl"), "row");
                break;
            case "dot":
                NeighborButton(_neighborRows, "Вложение   /   Кто сидел на клавиатуре.jpg", () => LaunchApplication("mosaic"), "row");
                break;
            case "cassette":
            case "tape":
                Site("cassette","Тат.Вики   /   Кассета с двумя названиями");
                Sound(2);
                break;
            case "mic": Site("film","Вакыт Online   /   Репортаж из клуба"); break;

            case "tires": Sound(0); break;
            case "ticket" when HasMark("coat"):
                Site("ticket","Тат.Вики   /   Ещё один билет");
                break;
        }
    }

    private void NeighborByline(Node parent, string author, string caption)
    {
        var page = author switch
        {
            "Алсу" => "social_alsu_profile",
            "Мансур" => "social_mansur_profile",
            "Фәридә" => "social_farida_school_album",
            "Наш авыл" => "social_community_avyl",
            _ => null
        };
        var id = "urman.oldpc:document/" + page;
        if (page != null && _bridge is { } bridge && bridge.OldPcDocuments.Any(x => x.Id == id)
            && bridge.IsOldPcDocumentAccessible(id))
            NeighborButton(parent, caption + "  →", () => NavigateBrowser("doc:" + id)).TooltipText = "Открыть страницу в Ялкыне";
        else NeighborLabel(parent, caption, "byline");
    }

    private void RenderRadioArchive()
    {
        var box = NeighborPaper(_neighborRows, "reply");
        NeighborLabel(box, "Вложение   /   Перед_песней.zip", "heading");
        if (!HasMark("radio"))
        {
            var password = new LineEdit { PlaceholderText = "Частота, 4 цифры", MaxLength = 5 };
            box.AddChild(password);
            var feedback = NeighborLabel(box, "Вечернюю частоту Мансур обсуждал на стене Ялкына.", "byline");
            void Check()
            {
                if (password.Text.Trim().Replace(".", "").Replace(",", "") != "6644")
                {
                    feedback.Text = "Архив не открылся. Нужна вечерняя волна, не дневная.";
                    password.SelectAll();
                    password.GrabFocus();
                    return;
                }
                SetMark("radio");
                RenderNeighbors(_neighborScroll.ScrollVertical);
            }
            password.TextSubmitted += _ => Check();
            NeighborButton(box, "Распаковать", Check, "selected");
            return;
        }

        NeighborLabel(box, "СТУДИЯ   /   дорожка 2   /   расшифровка", "byline");
        NeighborLabel(box, "Люция — А что он любит?\nГөлсинә — Ой, он сейчас скажет, что ничего. Подождите. Мансур! Какая тебе песня нравится?\n\n[Вдалеке открывается окно.]\n\nМансур — Вот эта.\nГөлсинә — Какая эта? Не играет ещё ничего.\nМансур — Ты когда посуду моешь, поёшь. Вот эту.\n\n[Пауза. Женщина смеётся.]\n\nГөлсинә — А давайте я вам напою. Только вы же запись выключили?");
        NeighborLabel(box, "Конец файла. Обратная сторона — «Зал».", "byline");
        NeighborButton(box, "Открыть переписку с последним рядом", () => ReadLetter(Correspondence.Single(x => x.Id == "ticket")));
    }

    private void RenderBackRow()
    {
        var room = NeighborPaper(_neighborRows, "reply");
        if (!HasMark("radio"))
        {
            NeighborLabel(room, "00:01   Вы послушайте сначала, что там до песни. Люция только что выслала.", "byline");
            NeighborButton(room, "Письмо с радио", () => ReadLetter(Correspondence.Single(x => x.Id == "air")));
            return;
        }
        NeighborLabel(room, "00:01   последний ряд   /   А вы откуда слушаете?");
        if (!HasMark("stage") && !HasMark("hall"))
        {
            void Answer(string location)
            {
                SetMark(location);
                RenderNeighbors(_neighborScroll.ScrollVertical);
            }
            NeighborButton(room, "Айдар   /   Со сцены", () => Answer("stage"), "row");
            NeighborButton(room, "Айдар   /   Из зала", () => Answer("hall"), "row");
            return;
        }
        NeighborLabel(room, HasMark("stage")
            ? "00:02   Айдар — Со сцены.\n00:03   последний ряд — Тогда вы меня не видите. Сейчас у двери помашу. Видно? Я как раз за тем местом, где во время концерта вы громче всех хлопали."
            : "00:02   Айдар — Из зала.\n00:03   последний ряд — Удобно? Мы тогда весь вечер с Мансуром пружину под сиденьем меняли. Он сел, послушал, говорит, внук всё равно ногами до пола не достанет.");
        NeighborLabel(room, "00:04   последний ряд — На какое место мне пальто положить? Только цифру напишите.");
        if (!HasMark("coat"))
        {
            var buttons = new HBoxContainer();
            room.AddChild(buttons);
            var hint = NeighborLabel(room, "Помню, на стене кто-то спрашивал, свободно ли.", "byline");
            foreach (var number in new[] { 6, 7, 8, 9 })
            {
                var seat = NeighborButton(buttons, number.ToString(), () =>
                {
                    if (number != 8)
                    {
                        hint.Text = number == 6 ? "Там проход у окна." : "Тут уже сидят. Мне бы между ними.";
                        return;
                    }
                    SetMark("coat");
                    RenderNeighbors(_neighborScroll.ScrollVertical);
                }, "selected");
                seat.CustomMinimumSize = new Vector2(44, 36);
                seat.Alignment = HorizontalAlignment.Center;
            }
            return;
        }
        NeighborLabel(room, "00:05   Айдар — 8\n00:06   последний ряд — Ага. Вот теперь ровно. Обернитесь.\n\nСбой доставки. Пользователь вышел из сети.", "byline");
        var reverse = NeighborPaper(_neighborRows, "paper");
        NeighborLabel(reverse, "Обратная сторона   /   Зал", "heading");
        NeighborLabel(reverse, "Слышно, как складывают стулья. Затем откуда-то совсем близко мальчик говорит «Бабушка, я тебя вижу».\n\nМужской голос — Айдар, ну отойди от микрофона. Там же всё запишется.\nМальчик — А потом я вырасту, послушаю.\nМужской голос — И что услышишь?\nМальчик — Тебя.");
    }

    private void ApplyNeighborPresentation()
    {
        if (_neighborPage is null) return;
        var high = _accessibility.HighContrast;
        var scale = (float)_accessibility.TextScale;
        var ink = high ? Colors.White : new Color("213044");
        var accent = high ? Colors.White : new Color(_inMail ? "104389" : "5b2a84");
        var edge = high ? "a7c7ec" : "bbcad7";
        foreach (var node in _neighborPage.FindChildren("*", "Control", true, false).OfType<Control>())
        {
            var role = node.HasMeta("role") ? node.GetMeta("role").AsString() : "";
            if (node is PanelContainer panel)
            {
                var bg = high ? "101a27" : role switch
                {
                    "brand" => _inMail ? "12548a" : "332151",
                    "header" => _inMail ? "d6effa" : "f2e7fc",
                    "columns" => "d8e6f4",
                    "fresh" => "f0f7ff",
                    "post" => "fff9ec",
                    "reply" => "eff4f7",
                    _ => "ffffff"
                };
                var style = DesktopStyle(bg, edge, 1, role == "brand" ? 5 : 10);
                if (role is "columns" or "fresh" or "letter")
                {
                    style.ContentMarginTop = style.ContentMarginBottom = 5;
                    style.BorderWidthTop = 0;
                }
                panel.AddThemeStyleboxOverride("panel", style);
            }
            if (node is Label label)
            {
                label.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
                label.AddThemeColorOverride("font_color", role == "body" ? ink : accent);
                label.AddThemeFontSizeOverride("font_size", (int)((role switch
                {
                    "heading" => 24, "byline" => 16, "unread" => 18, _ => 19
                }) * scale));
                label.AddThemeConstantOverride("line_spacing", 2);
            }
            if (node is LineEdit edit)
            {
                edit.AddThemeStyleboxOverride("normal", DesktopStyle(high ? "101a27" : "ffffff", edge, 1, 7));
                edit.AddThemeStyleboxOverride("focus", DesktopFocus(high));
                edit.AddThemeColorOverride("font_color", ink);
                edit.AddThemeColorOverride("font_placeholder_color", high ? Colors.White : new Color("566980"));
                edit.AddThemeFontSizeOverride("font_size", (int)(18 * scale));
            }
            if (node is not Button button) continue;
            bool light = role is "tab" or "selected";
            var background = role switch
            {
                "current" => high ? "254461" : "f8fbff",
                "selected" => _inMail ? "10518a" : "623195",
                _ => "00000000"
            };
            button.AddThemeStyleboxOverride("normal", DesktopStyle(background, edge, 0, 6));
            button.AddThemeStyleboxOverride("hover", DesktopStyle(_inMail ? "146b98" : "723a91", edge, 0, 6));
            button.AddThemeStyleboxOverride("pressed", DesktopStyle("133d76", edge, 0, 6));
            button.AddThemeStyleboxOverride("focus", DesktopFocus(high));
            button.AddThemeColorOverride("font_color", light ? Colors.White : accent);
            button.AddThemeColorOverride("font_focus_color", light ? Colors.White : accent);
            button.AddThemeColorOverride("font_hover_color", Colors.White);
            button.AddThemeColorOverride("font_pressed_color", Colors.White);
            button.AddThemeFontSizeOverride("font_size", (int)((role is "row" or "current" or "tab" ? 20 : 17) * scale));
        }
    }
}
