using Godot;
using System.Text;

namespace Urman.Godot;

// Local copies of two sites. The newspaper is fiction inside the game. Existing
// campaign sources stay in the browser so that reading rules and citations apply.
public partial class OldPcUi
{
    private sealed record PortalArticle(string Id, string Section, string Stamp, string Title,
        string Lead, string Body, string Response, string See, string? Clip = null);

    private const string LocalDesk = "Кара-Урман";
    private const string WireDesk = "По телетайпу";
    private const string WikiDesk = "Тат.Вики";

    private static readonly PortalArticle[] PortalArchive =
    [
        new("film", LocalDesk, "18:42  /  Культура", "На плёнке из клуба нашлась третья сторона",
            "На субботнем показе в Кара-Урмане зал дважды попросил поставить начало. Всех интересовали сорок секунд до титров.",
            """
            В кадре мужчина несёт через луг длинную скамью. На другом конце пусто. Чуть дальше за край берётся девочка в белой панаме, и скамья перестаёт подпрыгивать. В первом ряду у экрана сразу поднялись три руки. Все трое помнили, как были той девочкой.

            Коробку с надписью «Сабантуй. Дубль» отыскали за шкафом, когда тянули кабель для нового проектора. На одной щеке катушки написано «начало», на другой — «конец». Под бумажным кругом внутри нашёлся ещё один короткий ролик. Его и пустили первым, пока гости рассаживались.

            К концу вечера в клуб принесли две панамы и снимок со двора. На снимке у всех девочек одинаковые панамы. Подпись к показу решили оставить короткой. «Несут скамью. До начала праздника».

            Звук с узкой дорожки прочесть пока не удалось. На последние полметра плёнки кто-то наклеил кусочек зелёного билета. Фотографию билета мы отдали в отдел писем.
            """,
            "kinomeh  •  Уберите музыку из ролика в интернете. Там слышно, как у скамейки ножка по камню стукнула. За этим я и приходил.",
            "bench", "ОТПРАВЛЕНИЕ  ·  часы и минуты, четыре окошка. Последнее окошко пробито на семёрке."),

        new("milk", LocalDesk, "16:08  /  Хозяйство", "Кто оставляет мелочь под бидоном",
            "За месяц на молочном столике у дороги набралось достаточно денег, чтобы заменить обе доски. Сдачу никто не забрал.",
            """
            В половине шестого утра на скамье уже шесть банок. Под одной из них красная крышка, а в крышке монеты. Их перекладывают в жестянку от леденцов. Водитель развозки эту жестянку знает давно. Спрашивает только, отчего сделали такую тяжёлую.

            Порядок завели после того, как на старых досках стала качаться трёхлитровая банка. Первый оставил под ней монету для ровности. Соседи решили, что собирают на ремонт. Спустя три недели деньги пересчитали и поехали за деревом.

            Вчера столик вернули. Банки теперь стоят ровно, а мелочь появилась опять. Мы дождались хозяина красной крышки. Он молча вынул из кармана один винт, подложил под ножку и показал нам на дорогу. С каждой весной обочина сползает к канаве ещё на палец.

            В смету следующего года редакция просит включить кирпич.
            """,
            "Роза  •  Крышку прошу оставить. Синяя у меня протекает.", "coins"),

        new("bus", LocalDesk, "14:30  /  Транспорт", "Последний автобус стал предпоследним",
            "В расписании на повороте появилась новая строка. Перевозчик о дополнительном рейсе узнал от нашего корреспондента.",
            """
            Свободную строчку под вечерним рейсом заполнили шариковой ручкой. Вместо времени там стоит «как закроют магазин». В среду ждать остались четыре человека, два мешка с комбикормом и ваш корреспондент.

            В семь без пяти мимо прошёл пустой автобус. Через десять минут продавщица опустила жалюзи. Ещё через пять к остановке задним ходом подкатил синий фургон с двумя рядами сидений. Водитель спросил, кто до развилки, и взял у нас мешок.

            Оказалось, в магазине договорились возвращать с оказией пустые ящики. Домой по той же дороге ездит смена пекарни. Надпись оставили для неё, когда у одного из пекарей сломался телефон.

            В четверг на остановке появилась приписка «только свои». К обеду слово «свои» обвели сердечком. Перевозчик всё же просит приходить к печатному времени.
            """,
            "Пассажир  •  Вы так и не написали, успели ли сами. — Редакция  •  До развилки да.", "stop"),

        new("tape", LocalDesk, "12:04  /  Звук", "На кассете с выпускного пятнадцать минут идёт дождь",
            "В ДК оцифровали запись школьного вечера. За копией пустой стороны пришло вдвое больше людей, чем за концертом.",
            """
            В конце первой стороны директор желает счастливой дороги. Потом щёлкает кнопка. На обороте стучат крупные капли, вдали заводится мотоцикл. Если надеть наушники, минуте на девятой можно разобрать два голоса. Один спрашивает, всем ли хватило места.

            «Мы там под козырьком простояли до ночи. У меня тогда новые туфли были, я их домой в пакете несла», — объяснила одна из выпускниц. Её сын попросил вырезать шум. Копию ему сделали отдельно.

            Сотрудник клуба сначала решил, что кассета тянет. Но часы за открытым окном отбивают четверть ровно через пятнадцать минут после начала записи. Тот же бой есть на любительском фильме про луг.

            Бумажную вкладку развернули для сканирования. На обороте оказался зелёный проездной. В архив передали обе стороны.
            """,
            "no_name  •  У кого запись после концерта, где мы идём босиком, пожалуйста, не выкладывайте. Пришлите мне.", "film",
            "Контролёр написал поверх тарифа «за час до шести утра». Первая пара окошек — часы по станционному времени."),

        new("shop", LocalDesk, "10:18  /  Торговля", "«Миләш» неделю торгует половиной витрины",
            "За правым стеклом сельпо теперь выставлены вещи, которые покупатели забыли по дороге домой. Левое стекло осталось под товар.",
            """
            Самой дорогой вещью оказался ключ с пультом. Его забрали через семь минут. Дольше всех на свету стоит стеклянная дверца от буфета. Её принесли с просьбой подержать до вечера, когда растает лёд на крыльце. На улице уже косят траву.

            Продавщица ведёт список в школьной тетради. Со слов обратившегося она записывает примету, которой с улицы не видно. У одной варежки внутри зашит маленький карман. В кармане лежит сложенный вчетверо автобусный билет.

            Мы спросили, идут ли охотнее за покупками. В ответ нам показали накладную на семечки. До перестановки одного мешка хватало на месяц. Теперь у витрины собираются компаниями, особенно к вечеру.

            Владельца стекла просят прийти с полотенцем. Ручку при переезде сняли, брать неудобно.
            """,
            "дед_с_велосипедом  •  Видел у вас насос. Если прижать большим пальцем, он качает? Тогда мой.", "glass"),

        new("river", LocalDesk, "08:57  /  Спорт", "Участники гонки по реке пришли пешком",
            "На финише у моста судье принесли девять деревянных корабликов. Десятый прошёл дистанцию в кузове самосвала.",
            """
            Стартовали выше по течению. На каждом корпусе химическим карандашом вывели номер, а на берегу у поворота выставили наблюдателя с биноклем. Первый же порыв ветра согнал весь флот в заводь.

            Правила разрешали поправить судно палкой. Длину палки и число поправок забыли оговорить. За двадцать минут команды разобрали ограждение из прутьев, по пояс вошли в воду и перенесли кораблики через мелкое место. Дальше решили уже не выпускать их из рук.

            Победил номер десять. Его днём раньше увезли вместе с песком и выгрузили возле финиша. Судья занёс результат в отдельную графу «с доставкой». Главный приз, банку краски, разделили на всех.

            К следующему старту собираются пустить по реке один пустой спичечный коробок. Если доплывёт, объявят регистрацию.
            """,
            "Болельщик  •  У десятого водителя на награждение хоть позвали?", "boats"),

        new("coast", WireDesk, "23:55  /  Морская биржа", "Северная биржа приостановила торги тенью",
            "В порту Верхнего Берега грузчики третью неделю получают надбавку за полдень. Местное солнце по-прежнему стоит над пакгаузом.",
            """
            Право поставить ящик в тени портового навеса здесь продают на торгах с первым ударом колокола. Обычно к вечеру полоса прохлады проходит все шесть причалов. В этом сезоне хозяева шестого не получили ни одной минуты.

            Владелец партии груш прислал в палату жалобу на восковой табличке и копию по закрытой спутниковой линии. Копия пришла раньше, но открыть дело позволила только табличка. В приложении к ней обнаружили сухой грушевый лист.

            Управляющий портом велел проверить крепления навеса. По заключению мастеров, тот отбрасывает тень в полном объёме. Претензии к направлению предложено предъявить смотрителю времени. Смотритель в отъезде с начала долгого дня.

            Вечерняя сессия состоится при первом подходящем закате. Курс одной прохладной минуты пока закрепили на уровне двух мер льда.
            """,
            "Биржевой листок  •  Вчерашнюю котировку просим читать вверх ногами. У нас сломался приёмный барабан.", "clocks"),

        new("coins", WireDesk, "21:09  /  Финансы", "Монетный двор начал выкупать собственные пуговицы",
            "Казначейство Двух Уездов заявило о нехватке разменных денег. Недостающую часть выпуска нашли на мундирах почтовой службы.",
            """
            На слушаниях показали два одинаковых медных кружка. На одном видна башня, на другом та же башня с двумя отверстиями в окнах. Начальник чеканного цеха опознал оба изделия и попросил принести его очки.

            Заказ на пуговицы поступил в тот день, когда у казначейства кончилась лента в счётной машине. Мастер поставил на соседний станок запасную форму. Из-за густого тумана курьер с актом замены до сих пор кружит над площадью.

            Обмен проходит у любого почтового окошка. Служащие принимают мундир целиком, отпарывают медь и пришивают на её место перламутр. За первый час в оборот вернулась половина жалованья речной стражи.

            До конца квартала продавцам советуют держать под прилавком катушку ниток. В указе отдельно сказано, что сдачу можно пришить покупателю только с его согласия.
            """,
            "Читатель из низовьев  •  А с рукавов уже принимают? У нас вчера брали только с груди.", "milk"),

        new("clocks", WireDesk, "17:14  /  Связь", "Города по разные стороны пролива обменялись вторниками",
            "Первый после перерыва сеанс связи между столицами длился девять секунд. Стороны успели договориться, кому достанется утро.",
            """
            Западный берег живёт по времени маяка. На восточном с прошлого разлива отсчитывают сутки по включению уличного света. После замены фонарей разница выросла до одного рабочего дня. В минувшую среду оба берега потребовали плату за один и тот же вторник.

            Посредником выступил паромщик. В носовой части судна он повесил один календарь, в кормовой другой. Согласованный экземпляр договора доставили к середине пролива на двух беспилотных лодках и сшили парусной иглой.

            Пока типографии готовят новый тираж, во вторник до обеда разрешено пользоваться старыми билетами. Опоздавшие смогут повторно попробовать уехать на восток, если сохранят корешок.

            К телеграмме по ошибке приложили обрывок расписания узкоколейки. Наши читатели опознали зелёную бумагу по снимку из клуба.
            """,
            "Поправка  •  В утреннем выпуске мы перепутали берега. Оставляем как есть до ближайшего вторника.", "train",
            "Штемпель на зелёной полосе — ровно четверть шестого утра. Рядом карандашом «до отхода ещё две минуты»."),

        new("boats", WireDesk, "15:31  /  Промышленность", "Верфь спустила на воду вторую половину города",
            "После торжественной церемонии мэр восточной половины попросил вернуть бухгалтерию. Её забыли отсоединить от набережной.",
            """
            Новый жилой квартал построили на широких плоскодонках. На лето их уводят к устью за прохладой. Зимой дома собираются вокруг тёплого источника. У каждой квартиры есть два адреса и короткий причальный канат.

            Вчера при отчаливании вместе с домами отошла контора портовых сборов. С берега долго махали платками. Жители решили, что так полагается провожать первый рейс, и махали в ответ простынями. Неладное заметили к обеду, когда в столовую пришли люди в форменных фуражках.

            Сейчас квартал удерживают на месте моторы трёх плавучих мельниц. Кассир уже перевёл деньги обратно на берег. Для этого пришлось развернуть антенну и поднять на мачте жёлтый флаг.

            По данным лоцмана, первыми в родную гавань вернутся подвалы. У них небольшая осадка и собственный буксир.
            """,
            "Из сводки погоды  •  В южных районах города ожидается встречное течение.", "river"),

        new("train", WireDesk, "05:17  /  Дороги", "Ночной поезд прибыл раньше постройки вокзала",
            "В Большой Степи открыли зал ожидания для пассажиров, вышедших три урожая назад на пустой перрон.",
            """
            Первые недели пассажиры жили в спальных вагонах. Потом машинисту понадобились колёса для обратной дороги. Из оставшихся кузовов сложили гостиницу, поставили чайник и попросили у дорожной канцелярии табличку с названием станции.

            Канцелярия ответила, что до утверждения названия поезд не мог здесь остановиться. Однако бортовой самописец на берёзовой пластине сохранил след торможения и два коротких гудка. По этому следу землемеры и провели ось будущего здания.

            Вчера в новом зале впервые заработало табло. Оно показывает единственный рейс и всё время мигает словом «посадка». Из прежних пассажиров уезжать согласился один проводник. Остальные открыли перед вокзалом рынок.

            Фотограф агентства передал нам крупный план билета проводника. В зубцах компостера остался крошечный клочок киноплёнки.
            """,
            "Дежурный  •  Публикуете время по своим часам. А мы на них живём.", "tape",
            "Порядок цифр слева направо. Код билета совпадает со временем отправления. Ноль в начале тоже пробить."),

        new("glass", WireDesk, "02:22  /  Наука", "Обсерватория признала окно самостоятельным небесным телом",
            "Светлое пятно в южной части неба за семь сезонов ни разу не сдвинулось относительно стола старшего наблюдателя.",
            """
            Первые координаты пятна занесли тушью в судовой журнал. Затем объект дважды попал в автоматический обзор неба. При наведении трубы с соседнего холма пятно исчезало. На родной площадке его удавалось наблюдать даже днём.

            В пятницу в куполе заменили раму. Объект разделился надвое. Одна половина осталась у стола, другую увезли на телеге в мастерскую. Наблюдатели сопровождали её до самой окраины, передавая координаты по переносной станции.

            Мастер попросил хлопчатую тряпку. Совет обсерватории собрался в полном составе и постановил отложить мытьё до конца сезона. За это время обе половины должны успеть получить собственные имена.

            Ближайшей ночью пройдёт открытое наблюдение. Желающих просят захватить стул и не дышать на стекло.
            """,
            "Хозяйственный отдел  •  Раму ждём обратно до заморозков. Ведомость на неё ещё у меня.", "shop"),

        new("bench", WikiDesk, "Места  /  устная история", "Скамья у луга",
            "Разговорное название места сбора перед Сабантуем в Кара-Урмане. В разные годы на этом месте стояли разные скамьи.",
            """
            Узнать старую можно по вырезу под ладонь на правом конце. Когда доска треснула, из толстой проволоки согнули две ручки. На поздних фотографиях одна ручка примотана синей лентой.

            Во время праздника скамью уносили к столам. Договорившиеся встретиться «у скамьи» всё равно ждали на месте, откуда её унесли.
            """,
            "Обсуждение  •  Сам нёс её в клуб. Ручки были от двух разных вёдер. Про синюю ленту подтверждаю.", "film"),

        new("stop", WikiDesk, "Дороги  /  указатель", "Поворот, остановка",
            "В деревенской переписке слово «поворот» встречается и в значении остановки, и в значении самой развилки.",
            """
            Для фотографий различие существенное. На снимке от остановки за спиной у пассажиров обычно видно край расписания. У развилки автобус забирал тех, кто выходил к дороге с другой стороны.

            В одном и том же альбоме встречаются подписи «до поворота» и «после». Составитель уточнил, что считал от дома, а на обратном пути снимал из заднего окна.
            """,
            "История правок  •  Точное расстояние убрано. Первый автор мерил шагами по снегу, второй ехал на велосипеде.", "bus"),

        new("cassette", WikiDesk, "Медиатека  /  носители", "Кассета с двумя названиями",
            "В клубной описи единственная кассета с двумя номерами. Первый присвоен концерту, второй — записи дождя на обороте.",
            """
            На картонном вкладыше по краю проведена синяя черта. Она совпадает с уровнем ленты в левом окошке перед началом дождя. Так нужный фрагмент находили на магнитофонах без счётчика.

            При переносе в цифровую картотеку обе стороны объединили. По просьбе слушателей в начале второй стороны оставили щелчок клавиши.
            """,
            "Обсуждение  •  Если у кого остался футляр, посмотрите бумажку под белым пластиком. Там было расписание.", "tape"),

        new("ticket", WikiDesk, "Краеведение  /  предметы", "Зелёный билет",
            "Условное название четырёх фрагментов, которые редакция «Округа» собрала в одной папке. Название станции нигде не сохранилось.",
            """
            На первом снимке видна мелкая сетка для компостера. Фрагмент с кассетной обложки по ширине совпадает с ней. Ещё два снимка пришли в составе международной ленты, оба без указания года.

            Метка «отправление» относится к четырём окошкам вместе. Первыми пробивали часы, затем минуты. Чтобы запросить оборотную сторону билета в газетном архиве, введите эти четыре цифры в поиск.
            """,
            "От редакции  •  Все четыре фрагмента можно вырезать из статей и положить рядом в папку «Билет».", "clocks")
    ];

    private LineEdit _portalQuery = null!;
    private RichTextLabel _portalPage = null!;
    private OldPcPortalBanner _portalSky = null!;
    private OldPcPortalPress _portalPress = null!;
    private VBoxContainer _portalRail = null!;
    private ScrollContainer _portalScroll = null!;
    private HFlowContainer _portalNav = null!;
    private Button _portalBack = null!;
    private object? _portalSession;
    private readonly HashSet<string> _portalClips = [];
    private readonly HashSet<string> _portalRead = [];
    private readonly List<(string Route, int Offset)> _portalHistory = [];
    private string _portalRoute = "wiki";
    private int _portalRevision;

    private void BuildPortal(Control parent)
    {
        var tools = _portalNav = new HFlowContainer { Name = "Navigation" };
        parent.AddChild(tools);
        _portalBack = DesktopButton(tools, "Back", "←", () =>
        {
            if (_portalHistory.Count == 0) return;
            var last = _portalHistory[^1];
            _portalHistory.RemoveAt(_portalHistory.Count - 1);
            _portalRoute = last.Route;
            RefreshPortal(last.Offset);
        });
        _portalBack.TooltipText = "Назад";
        DesktopButton(tools, "Wiki", WikiDesk, () => OpenPortal(false));
        DesktopButton(tools, "News", "Округ", () => OpenPortal(true));
        DesktopButton(tools, "Ticket", "Билет", () => PortalGo("folder"));
        DesktopButton(tools, "Stamps", "Марки", () => PortalGo("stamps"));
        DesktopButton(tools, "Press", "Фотонабор", () => PortalGo("press"));
        _portalQuery = new LineEdit { Name = "Find", PlaceholderText = "Поиск по двум сайтам",
            CustomMinimumSize = new Vector2(158, 0), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MaxLength = 100 };
        tools.AddChild(_portalQuery);
        _portalQuery.TextSubmitted += PortalFind;
        DesktopButton(tools, "Search", "Найти", () => PortalFind(_portalQuery.Text));
        _portalPage = new RichTextLabel { Name = "Page", BbcodeEnabled = true, SelectionEnabled = true,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.All };
        _portalSky = new OldPcPortalBanner { Name = "Masthead" };
        parent.AddChild(_portalSky);
        var spread = new HBoxContainer { Name = "Spread", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        parent.AddChild(spread);
        _portalPage.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        spread.AddChild(_portalPage);
        _portalPress = new OldPcPortalPress { Name = "Press", Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        spread.AddChild(_portalPress);
        _portalPress.Changed = RememberPortalPress;
        _portalScroll = new ScrollContainer { Name = "Links", HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true };
        spread.AddChild(_portalScroll);
        _portalRail = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _portalRail.AddThemeConstantOverride("separation", 8);
        _portalScroll.AddChild(_portalRail);
        _portalPage.MetaClicked += meta => PortalGo(meta.AsString());
        RefreshPortal();
    }

    private void OpenPortal(bool news) => PortalGo(news ? "news" : "wiki");

    private void PortalFind(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) { _portalQuery.GrabFocus(); return; }
        PortalGo("find:" + text.Trim());
    }

    private void PortalGo(string route)
    {
        if (route.StartsWith("print:",StringComparison.Ordinal) && int.TryParse(route[6..],out int edition)
            && edition>=0 && edition<OldPcPortalPress.Editions.Length)
        {
            if (_portalPress.Edition != edition) _portalPress.Start(edition);
            route = "press";
        }
        if (route.StartsWith("doc:", StringComparison.Ordinal))
        {
            NavigateBrowser(route);
            return;
        }
        if (route.StartsWith("clip:", StringComparison.Ordinal))
        {
            _portalClips.Add(route[5..]);
            SetMark(route);
            route = "folder";
        }
        if (_portalRoute != route)
        {
            _portalHistory.Add((_portalRoute, (int)_portalPage.GetVScrollBar().Value));
            if (_portalHistory.Count > 64) _portalHistory.RemoveAt(0);
        }
        _portalRoute = route;
        RefreshPortal();
    }

    private void RefreshPortal(int offset = 0)
    {
        if (_portalPage is null) return;
        if (!ReferenceEquals(_portalSession, _bridge?.SessionIdentity))
        {
            _portalSession = _bridge?.SessionIdentity;
            _portalHistory.Clear();
            _portalRead.Clear();
            _portalClips.Clear();
            foreach (var entry in PortalArchive)
            {
                if (HasMark("clip:"+entry.Id)) _portalClips.Add(entry.Id);
                if (HasMark("article:"+entry.Id)) _portalRead.Add(entry.Id);
            }
            _portalQuery.Clear();
            _portalPress.Restore(_desktop.NeighborMarks.FirstOrDefault(x=>x.StartsWith("press:",StringComparison.Ordinal)));
        }
        _portalBack.Disabled = _portalHistory.Count == 0;
        var route = _portalRoute;
        var article = PortalArchive.FirstOrDefault(item => item.Id == route);
        var search = route.StartsWith("find:", StringComparison.Ordinal);
        var query = search ? route[5..] : "";
        _portalQuery.Text = query;
        var wiki = route is "wiki" or "press" or "stamps" or "prints" || article?.Section == WikiDesk;
        PaintPortal(wiki, article);
        if (route == "press") { _portalRevision++; return; }
        var contrast = _accessibility.HighContrast;
        var accent = contrast ? "ffe083" : wiki ? "006158" : "af1739";
        var muted = contrast ? "c4d2ec" : "53616c";
        var link = contrast ? "85deff" : wiki ? "0759a2" : "34247c";
        var visited = contrast ? "d7b6ff" : "73458d";
        int Px(int size) => (int)(size * _accessibility.TextScale);
        string Small(string text) => $"[font_size={Px(17)}][color=#{muted}]{text}[/color][/font_size]";
        string Heading(string text, int size) => $"[font_size={Px(size)}][b]{text}[/b][/font_size]";
        string Hot(string text) => $"[color=#{accent}]{text}[/color]";
        string Link(string id, string title) =>
            $"[url={id}][color=#{(_portalRead.Contains(id) ? visited : link)}][u]{EscapeBbCode(title)}[/u][/color][/url]";
        string StoryLink(PortalArticle story) => Link(story.Id, story.Title);
        var page = new StringBuilder();
        void Line(string text = "") => page.AppendLine(text);
        void Story(PortalArticle entry, bool lead)
        {
            Line(Small(entry.Stamp) + (HasMark("stamp:"+entry.Id) ? Hot("    [b]★[/b]") : ""));
            Line(Heading(StoryLink(entry), lead ? 28 : 22));
            if (lead) Line(entry.Lead);
            Line();
        }

        if (route == "prints")
        {
            Line(Hot(Heading("Плёнка Мансура",32)));
            Line("Выберите кадр. При переходе на другой снимок текущая раскладка сменится. Проявленные подписи останутся в альбоме.");
            Line();
            for(int i=0;i<OldPcPortalPress.Editions.Length;i++)
            {
                var shot=OldPcPortalPress.Editions[i];
                Line(Heading(Link("print:"+i,$"{i+1:00}   {shot.Name}"),22));
                if (HasMark("print:"+i)) Line(shot.Message);
                else Line(Small("Негатив"));
                Line();
            }
        }
        else if (route == "stamps")
        {
            Line(Hot(Heading("Альбом читателя", 33)));
            Line("Откройте публикацию и ответьте на вопрос справа. У каждой публикации своя марка.");
            Line();
            foreach (var section in new[] { WikiDesk, LocalDesk, WireDesk })
            {
                Line(Hot(Heading(section,23)));
                foreach (var entry in PortalArchive.Where(x=>x.Section==section))
                    Line((HasMark("stamp:"+entry.Id) ? Hot("★  ") : "·   ") + StoryLink(entry));
                Line();
            }
            if (_portalSky.Collected == PortalArchive.Length)
            {
                Line(Hot(Heading("Спецгашение   /   Письмо редактора", 26)));
                Line("Мансур, заберите, пожалуйста, свой конверт из окна выдачи. Четвёртый раз он к нам возвращается. Мы и адрес разглядывали под лампой, и почтальона меняли.");
                Line();
                Line("Только сегодня девочка со школы догадалась. Оказывается, обратный адрес написан мелко, в углу. А на всю лицевую сторону вы нарисовали свой дом. Так и носили к вам.");
                Line();
                Line("Я картинку перевернул, а вы там с внуком на крыльце. Когда успели на таком клочке?");
            }
        }
        else if (route == "folder" || query is "0517" or "05:17")
        {
            Line(Hot(Heading("Зелёный билет", 32)));
            Line(Small($"ОТДЕЛ ПИСЕМ   /   ВЫРЕЗКИ   •   {_portalClips.Count} из 4"));
            Line();
            if (query.Length > 0)
            {
                Line(Heading("Оборотная сторона   № 0517", 25));
                Line("""
                    Почерк с сильным наклоном, фиолетовые чернила.

                    «Я всё думал, кто же у нас с другого конца держал. Вот теперь прокрутил по кадрику. Девочка подбегает, только когда он уже у столов. А до того там внизу две маленькие руки. Остальное за доской.

                    Посмотри у себя на левой ладони. Видишь белую полоску? Ту проволоку я потом обмотал синей лентой. Ты ещё три дня на меня сердился.

                    И зачем ты всё спрашиваешь, когда я приехал. Я же с тобой эту скамью нёс».

                    В конверте лежит крошечный квадрат плёнки. Если поднять к свету, на нём видны четыре ноги. Две босиком.
                    """);
                Line();
                Line(Link("bench", "Тат.Вики  /  Кто обмотал ручку?"));
            }
            else
            {
                Line("Четыре обрывка одного билета попали в разные номера «Округа». Найдите их в статьях и введите в поиск время отправления. Нужно четыре цифры, включая ноль в начале.");
                Line();
                foreach (var piece in PortalArchive.Where(x => x.Clip != null))
                {
                    if (_portalClips.Contains(piece.Id))
                    {
                        Line(Hot("✂  " + piece.Clip));
                        Line(Small(StoryLink(piece)));
                    }
                    else Line("След ведёт сюда   →   " + StoryLink(piece));
                    Line();
                }
                Line(Link("ticket", "Что известно о билете"));
            }
        }
        else if (article is not null)
        {
            _portalRead.Add(article.Id);
            SetMark("article:"+article.Id);
            Line(Hot(Heading(article.Section, 21)) + "   /   " + Small(article.Stamp));
            Line(Heading(article.Title, 32));
            Line();
            Line($"[b]{article.Lead}[/b]");
            Line();
            Line(article.Body);
            Line();
            if (article.Clip != null)
            {
                Line(Hot(Heading("Вложение   /   обрывок билета", 21)));
                Line(article.Clip);
                Line(_portalClips.Contains(article.Id) ? Link("folder", "Открыть папку «Билет»")
                    : Link("clip:" + article.Id, "Вырезать и положить в папку «Билет»"));
                Line();
            }
            Line(Small(article.Response));
            Line();
            Line("См. также   →   " + StoryLink(PortalArchive.Single(x => x.Id == article.See)));
            Line(Link(wiki ? "wiki" : "news", wiki ? "Все страницы" : "Весь выпуск"));
        }
        else
        {
            if (search)
            {
                Line(Hot(Heading("Поиск по двум сайтам", 26)));
                Line("Запрос   «" + EscapeBbCode(query) + "»");
                Line();
            }
            else if (wiki)
            {
                Line(Hot(Heading("Вещи, места и люди", 32)));
                Line("Избранное   •   " + Link("ticket", "Зелёный билет") + "    " + Link("cassette", "Дождь на плёнке"));
                Line();
                Line(Hot(Heading("Из деревенской картотеки", 22)));
            }
            else
            {
                Line(Hot(Heading(route switch { "wire" => "За проливом", "local" => "Наши новости", _ => "Вечерняя лента" }, 32)));
                Line(Link("news", "Весь номер") + "    " + Link("local", LocalDesk) + "    " + Link("wire", WireDesk));
                Line(Small("Отдел писем   /   ") + Link("folder", "Куда вёл зелёный билет?"));
                Line();
            }
            var count = 0;
            if ((wiki || search) && _bridge is { } bridge)
            {
                foreach (var doc in bridge.OldPcDocuments.Where(x => x.Section == "tatarwiki" && bridge.IsOldPcDocumentAccessible(x.Id)))
                {
                    if (search && !MatchesGlobalQuery(doc.Title, doc.BodyMarkdown, query)) continue;
                    Line("•   " + Link("doc:" + doc.Id, doc.Title[(doc.Title.IndexOf(':') + 1)..].Trim()));
                    count++;
                }
                Line();
            }
            foreach (var desk in new[] { WikiDesk, LocalDesk, WireDesk })
            {
                if (!search && (wiki != (desk == WikiDesk) || route == "local" && desk != LocalDesk
                    || route == "wire" && desk != WireDesk)) continue;
                var first = true;
                foreach (var entry in PortalArchive.Where(x => x.Section == desk))
                {
                    if (search && !MatchesGlobalQuery(entry.Title,
                        $"{entry.Section} {entry.Stamp} {entry.Lead} {entry.Body} {entry.Response} {entry.Clip}", query)) continue;
                    if (first) Line(Hot(Heading(desk == WikiDesk ? "Тат.Вики   /   новые записи" : desk, 21)));
                    Story(entry, first && !search);
                    first = false;
                    count++;
                }
            }
            if (count == 0)
            {
                Line("Ничего не найдено. Попробуйте «билет», «кассета» или «клуб».");
                Line(Link("folder", "Проверить время отправления"));
            }
        }
        _portalPage.Text = page.ToString();
        var revision = ++_portalRevision;
        Callable.From(() =>
        {
            if (revision == _portalRevision && GodotObject.IsInstanceValid(_portalPage))
                _portalPage.GetVScrollBar().Value = offset;
        }).CallDeferred();
    }

    private sealed record StampQuiz(string Question, string A, string B, string C, int Answer, string Hint);
    private static readonly Dictionary<string,StampQuiz> PortalQuizzes = new()
    {
        ["film"] = new("Сколько панам в итоге принесли в клуб?", "Одну", "Две", "Три", 1, "Рук подняли больше, чем нашлось панам."),
        ["milk"] = new("Что в конце концов подложили под ножку?", "Винт", "Монету", "Кирпич", 0, "Кирпич пока только в смете."),
        ["bus"] = new("Кого подбирает синий фургон?", "Почтальонов", "Молочников", "Пекарей", 2, "Присмотритесь к тому, кто возвращается после смены."),
        ["tape"] = new("В чём девушка несла новые туфли?", "В руках", "В пакете", "В коробке", 1, "Сын потом просил убрать шум дождя."),
        ["shop"] = new("Что забыли в кармашке варежки?", "Билет", "Ключ", "Семечки", 0, "Предмет сложен вчетверо."),
        ["river"] = new("Чем наградили участников гонки?", "Прутьями", "Песком", "Краской", 2, "Приз принесли в банке."),
        ["coast"] = new("Что приложили к жалобе на восковой табличке?", "Билет", "Лист груши", "Мера льда", 1, "Подсказка в том, чем торговал жалобщик."),
        ["coins"] = new("Из чего сделали новые пуговицы?", "Перламутр", "Медь", "Жесть", 0, "Медь забрали в казну."),
        ["clocks"] = new("Кто помирил берега?", "Мэр", "Фонарщик", "Паромщик", 2, "Посреднику понадобились два календаря."),
        ["boats"] = new("Какая часть города вернётся в гавань первой?", "Бухгалтерия", "Подвалы", "Столовая", 1, "У них отдельный буксир."),
        ["train"] = new("Кто согласился уехать?", "Проводник", "Фотограф", "Землемер", 0, "Тот же человек дал свой билет для съёмки."),
        ["glass"] = new("Какой инструмент попросил мастер?", "Телескоп", "Компас", "Тряпку", 2, "Совет отложил работу до конца сезона."),
        ["bench"] = new("Чем обмотали одну из ручек?", "Синей лентой", "Проволокой", "Платком", 0, "На поздних снимках заметен цвет."),
        ["stop"] = new("Как узнать на снимке остановку?", "Знак поворота", "Край расписания", "Тень автобуса", 1, "Посмотрите за спины пассажиров."),
        ["cassette"] = new("Как находили дождь без счётчика?", "По щелчку", "По часам", "По синей черте", 2, "Метка совпадает с краем намотанной плёнки."),
        ["ticket"] = new("Какие окошки пробивали первыми?", "Часы", "Минуты", "Номер места", 0, "Посмотрите на слово «отправление».")
    };

    private void RememberPortalPress()
    {
        var old = _desktop.NeighborMarks.FirstOrDefault(x => x.StartsWith("press:",StringComparison.Ordinal));
        if (old != null) SetMark(old,false);
        SetMark(_portalPress.Snapshot);
        if (_portalPress.Complete) SetMark("print:"+_portalPress.Edition);
        PlayFoley(_portalPress.Complete ? "paper_open" : "ui_click");
        PaintPortal(true,null);
    }

    private void PaintPortal(bool wiki, PortalArticle? article)
    {
        var high = _accessibility.HighContrast;
        float scale = (float)_accessibility.TextScale;
        int Pt(int n) => (int)(n*scale);
        var press = _portalRoute=="press";
        var dark = high ? "111927" : wiki ? "063e46" : "271840";
        var baseColor = high ? "152237" : wiki ? "146475" : "573376";
        var bright = high ? "ffe479" : wiki ? "c1fd60" : "ffd068";
        var paper = high ? "0b121a" : wiki ? "f2fffa" : "fff8e9";
        var action = high ? "263c53" : wiki ? "0b7788" : "b52446";
        var stampCount = PortalArchive.Count(x=>HasMark("stamp:"+x.Id));
        _portalSky.Wiki=wiki;
        _portalSky.HighContrast=high;
        _portalSky.TextScale=scale;
        _portalSky.Collected=stampCount;
        _portalSky.CustomMinimumSize = new(0,Pt(96));
        _portalSky.QueueRedraw();
        _portalPage.Visible=!press;
        _portalPress.Visible=press;
        _portalPress.HighContrast=high;
        _portalPress.QueueRedraw();
        _portalPage.AddThemeStyleboxOverride("normal",DesktopStyle(paper,baseColor,2,18));
        _portalPage.AddThemeColorOverride("default_color", new Color(high?"ffffff":wiki?"163438":"322444"));
        _portalPage.AddThemeConstantOverride("line_separation",Pt(4));
        _portalPage.AddThemeFontSizeOverride("normal_font_size",Pt(21));
        _portalPage.AddThemeFontSizeOverride("bold_font_size",Pt(22));
        _portalScroll.CustomMinimumSize=new(310*Math.Min(scale,1.35f),0);
        _portalScroll.AddThemeStyleboxOverride("panel",DesktopStyle(dark,high?"ffffff":dark,1,11));
        _portalScroll.ScrollVertical=0;
        foreach (var old in _portalRail.GetChildren()) { _portalRail.RemoveChild(old); old.QueueFree(); }

        void StyleButton(Button btn,bool selected=false,bool sidebar=false)
        {
            btn.AddThemeStyleboxOverride("normal",DesktopStyle(selected?bright:sidebar?baseColor:dark,high?"ffffff":dark,1,sidebar?9:7));
            btn.AddThemeStyleboxOverride("hover",DesktopStyle(action,bright,2,sidebar?8:6));
            btn.AddThemeStyleboxOverride("pressed",DesktopStyle(baseColor,bright,2,sidebar?8:6));
            btn.AddThemeStyleboxOverride("focus",DesktopFocus(true));
            btn.AddThemeFontSizeOverride("font_size",Pt(18));
            btn.AddThemeColorOverride("font_color",new Color(selected?"14152f":"ffffff"));
            btn.AddThemeColorOverride("font_focus_color",new Color(selected?"14152f":"ffffff"));
            btn.AddThemeColorOverride("font_hover_color",Colors.White);
            btn.AddThemeColorOverride("font_pressed_color",Colors.White);
            btn.AddThemeColorOverride("font_disabled_color",new Color("9296a0"));
            btn.AddThemeStyleboxOverride("disabled",DesktopStyle(dark,dark,1,7));
            btn.MouseDefaultCursorShape=Control.CursorShape.PointingHand;
        }
        foreach (var button in _portalNav.GetChildren().OfType<Button>())
        {
            var current = _portalRoute switch
            {
                "folder"=>"Ticket", "stamps"=>"Stamps", "press"=>"Press",
                _ when _portalRoute.StartsWith("find:",StringComparison.Ordinal) => "Search",
                _ => wiki?"Wiki":"News"
            };
            StyleButton(button,button.Name==current);
        }
        _portalQuery.AddThemeFontSizeOverride("font_size",Pt(18));
        _portalQuery.AddThemeStyleboxOverride("normal",DesktopStyle(paper,baseColor,2,7));
        _portalQuery.AddThemeColorOverride("font_color",new Color(high?"ffffff":dark));
        _portalQuery.AddThemeColorOverride("font_placeholder_color",new Color(high?"cad1de":"535666"));
        Label Caption(string text, int size=18, bool accent=false)
        {
            var label = new Label { Text=text, AutowrapMode=TextServer.AutowrapMode.WordSmart };
            label.AddThemeColorOverride("font_color",new Color(accent?bright:"ffffff"));
            label.AddThemeFontSizeOverride("font_size", Pt(size));
            _portalRail.AddChild(label);
            return label;
        }
        Button Pick(string label,Action choose,bool selected=false)
        {
            var button = DesktopButton(_portalRail,"Link"+_portalRail.GetChildCount(),label,choose);
            button.AutowrapMode=TextServer.AutowrapMode.WordSmart;
            button.Alignment=HorizontalAlignment.Left;
            StyleButton(button,selected,true);
            return button;
        }
        if (press)
        {
            var n=_portalPress.Edition;
            var editions=OldPcPortalPress.Editions;
            var item=editions[n];
            int won=Enumerable.Range(0,editions.Length).Count(i=>HasMark("print:"+i));
            Caption($"ФОТОНАБОР   {n+1:00} / {editions.Length}",17,true);
            Caption(item.Name,26);
            Caption($"Ходов   {_portalPress.Steps}     •     Снимков   {won}/{editions.Length}",17,true);
            if (_portalPress.Complete)
            {
                Caption("Проявлено!",22,true);
                Caption(item.Message);
                Pick("Следующий снимок  →",()=>_portalPress.Start((n+1)%editions.Length),true);
                Pick("Новая раскладка",()=>_portalPress.Start(n,random:true));
            }
            else
            {
                Caption("Соберите узор справа. Щелчок меняет клетку и её соседей сверху, снизу и по бокам.");
                Caption("Стрелки и пробел тоже работают.",16,true);
                Pick("Подсветить ход",_portalPress.Hint,true);
                Pick("Отменить ход",_portalPress.Undo);
                Pick("Сначала",()=>_portalPress.Start(n));
            }
            Pick("Все снимки",()=>PortalGo("prints"));
        }
        else if (article!=null)
        {
            var quiz=PortalQuizzes[article.Id];
            var key="stamp:"+article.Id;
            if (HasMark(key))
            {
                Caption("★   МАРКА В АЛЬБОМЕ",19,true);
                Caption(quiz.Question);
                Caption(new[]{quiz.A,quiz.B,quiz.C}[quiz.Answer],23,true);
                var next=PortalArchive.FirstOrDefault(x=>!HasMark("stamp:"+x.Id));
                if (next!=null) Pick("Ещё вопрос   →",()=>PortalGo(next.Id),true);
                Pick($"Альбом   ·   {stampCount}/16",()=>PortalGo("stamps"));
            }
            else
            {
                Caption("ВОПРОС ЗА МАРКУ",19,true);
                Caption(quiz.Question,21);
                var options = new[]{quiz.A,quiz.B,quiz.C};
                var note = Caption("Ответ есть в тексте.",16,true);
                for(int i=0;i<options.Length;i++)
                {
                    int choice=i;
                    Pick($"{i+1}     {options[i]}",()=>
                    {
                        if (choice!=quiz.Answer) { note.Text=quiz.Hint; PlayFoley("ui_click"); return; }
                        PlayFoley("paper_open");
                        SetMark(key);
                        PaintPortal(wiki,article);
                    });
                }
            }
            Caption("ЕЩЁ ПО ТЕМЕ",16,true);
            Pick(PortalArchive.Single(x=>x.Id==article.See).Title,()=>PortalGo(article.See));
            Pick(wiki?"←  Картотека":"←  Весь номер",()=>PortalGo(wiki?"wiki":"news"));
        }
        else
        {
            Caption(wiki?"БЮРО НАХОДОК":"КЛУБ ЧИТАТЕЛЕЙ",19,true);
            Caption($"Марок собрано   {stampCount}/16");
            Pick("Открыть альбом",()=>PortalGo("stamps"));
            Caption("ФОТОЛАБОРАТОРИЯ",17,true);
            Caption("Восстановите двенадцать снимков на световом табло.");
            Pick("▶   Фотонабор",()=>PortalGo("press"),true);
            Pick("Плёнка Мансура",()=>PortalGo("prints"));
            Caption("ОТДЕЛ ПИСЕМ   /   БИЛЕТ",17,true);
            Caption($"Обрывков   {_portalClips.Count}/4");
            Pick("Папка с вырезками",()=>PortalGo("folder"));
            Pick(wiki?"Случайная страница":"Случайная новость",()=>
            {
                var entries=PortalArchive.Where(x=>(x.Section==WikiDesk)==wiki).ToArray();
                PortalGo(entries[Random.Shared.Next(entries.Length)].Id);
            });
        }
    }
}
