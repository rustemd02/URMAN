using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Urman.Godot;

public partial class MilashMarket : Node3D
{
    private enum TillState { Shopping, Unloading, Loaded, Running, Total, Paying }
    private enum ScanStep { Advance, Read, Return }
    private ScanStep _scanStep;
    private readonly Transform3D[] _liftStart = new Transform3D[BasketLimit];
    private int[] _liftOrder = [];
    private int _liftIndex;
    private bool _startAfterUnload;
    private float _stageTime;
    private TillState _tillState;
    private InteractionTarget _beltButton = null!, _paymentRay = null!, _receiptRay = null!;
    private InteractionTarget _reviseButton = null!;
    private StandardMaterial3D _reviseLight = null!;
    private Node3D _greenKey = null!, _divider = null!, _receipt = null!;
    private MeshInstance3D _scanFlash = null!;
    private Label3D _bill = null!, _receiptText = null!;
    private readonly Node3D[] _beltSeams = new Node3D[5];
    private AudioStreamPlayer3D _beep = null!;
    private float _advance, _pressedTime, _flashTime;
    private int _scanned, _tillGeneration;
    private const float ScanX = 3.24f, Pitch = .232f;
    private int BasketTotal() => _basket.Sum(entry => ItemPrice(entry.Id));
    private static StandardMaterial3D TillFinish(string hex, float roughness, float metal = 0f) =>
        new() { AlbedoColor = new Color(hex), Roughness = roughness, Metallic = metal };

    private void BuildCheckout()
    {
        BuildCarts();
        var counter = new StaticBody3D { Name = "Checkout", CollisionLayer = 2, CollisionMask = 0 };
        AddChild(counter);
        counter.AddChild(new CollisionShape3D { Name = "CheckoutBody", Position = new(2.65f, .44f, 3.25f),
            Shape = new BoxShape3D { Size = new(2.7f, .88f, .60f) } });
        var metal = TillFinish("c8d1d1", .28f, .78f);
        var black = TillFinish("252c30", .47f);
        var ivory = TillFinish("f4ebce", .41f);
        var glass = new StandardMaterial3D
        {
            AlbedoColor = new Color(.32f,.51f,.54f,.17f), Roughness = .09f, MetallicSpecular = .62f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        BuildTillCabinet(counter, metal, black, ivory);
        using (var arrow = new SurfaceTool())
        {
            arrow.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var vertex in new[] { new Vector3(-.026f, .014f, -.032f), new Vector3(.033f, .014f, 0), new Vector3(-.026f, .014f, .032f) })
            {
                arrow.SetNormal(Vector3.Up);
                arrow.AddVertex(vertex);
            }
            _greenKey.AddChild(new MeshInstance3D { Name = "ForwardArrow", Mesh = arrow.Commit(),
                MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.White, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } });
        }
        _beltButton = Target(counter, "counter", "Выложить покупки на ленту", new(1.51f, .945f, 3.03f), new(.32f, .23f, .25f), PressBelt);
        BuildTillScanner(counter, metal, black, glass);
        BuildTillPayment(counter, metal, black, glass);
        // A separate key on the near lip, clear of the card reader's hit box.
        TillPart(counter, "CancelBezel", new(2.65f,.895f,2.994f), new(.15f,.03f,.094f), black, .008f);
        _reviseLight = ShellGlow("ffb122", .76f);
        var key = TillPart(counter, "CancelKey", new(2.65f,.92f,2.994f), new(.122f,.026f,.078f), _reviseLight, .008f);
        TillText(key, new(0,.014f,0), "×", .0021f, new Color("342311"), true);
        _reviseButton = Target(counter, "revise", "Изменить покупки без оплаты",
            new(2.65f,.944f,2.994f), new(.24f,.16f,.16f), ReviseBasket);
        EnableRevision(false);
        BuildThermalPrinter(counter, metal, black, ivory, glass);
        HideSlip();
        _beep = new AudioStreamPlayer3D { Name = "BarcodeTone", Position = new(ScanX, .91f, 3.25f), Stream = BarcodeSound(),
            Bus = AudioSettingsService.SfxBus, VolumeDb = -16, MaxDistance = 6, UnitSize = 2 };
        counter.AddChild(_beep);
    }

    private static AudioStreamWav BarcodeSound()
    {
        const int rate = 22050, length = rate / 12;
        var bytes = new byte[length * 2];
        for (var i = 0; i < length; i++)
        {
            var amp = Math.Min(1, Math.Min(i / 48d, (length - i) / 270d));
            var value = (short)(Math.Sin(i * (Math.PI * 2 * 1570 / rate)) * 19000 * amp);
            bytes[2 * i] = (byte)value;
            bytes[2 * i + 1] = (byte)(value >> 8);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = bytes };
    }

    private bool _retrySaveOnReceipt;
    private bool _receiptSavePending;

    private void HideSlip()
    {
        _retrySaveOnReceipt = false;
        _receiptSavePending = false;
        _feedMotor.Stop();
        _receipt.Visible = false;
        _receiptRay.SetPresentationEnabled(false);
    }

    private async Task RetryReceiptSaveAsync()
    {
        var session = _session;
        var generation = _tillGeneration;
        if (_receiptSavePending || !_retrySaveOnReceipt || _bridge is null || session is null
            || !ReferenceEquals(session, _bridge.SessionIdentity)) return;
        _receiptSavePending = true;
        _receiptRay.Prompt = "Сохраняем покупку…";
        bool saved = false;
        try { saved = await _bridge.SaveCheckpointAsync(force: true); }
        catch (Exception error) { GD.PushError($"Milash receipt checkpoint: {error.Message}"); }
        if (!IsInstanceValid(this) || !IsInsideTree() || generation != _tillGeneration
            || !ReferenceEquals(session, _session) || !_receiptSavePending) return;
        _receiptSavePending = false;
        _receiptRay.Prompt = "Повторить сохранение покупки";
        if (!ReferenceEquals(session, _bridge.SessionIdentity)) return;
        if (saved) CollectPrintedSlip();
        if (IsInstanceValid(_player))
            Hint(saved ? "Чек у вас. Игра сохранена."
                : "Покупка оплачена. Сохранить не удалось. Нажмите на чек ещё раз или сохранитесь через меню.");
    }

    private void EnableRevision(bool enabled)
    {
        _reviseButton.SetPresentationEnabled(enabled);
        _reviseLight.EmissionEnabled = enabled;
    }

    private void ReviseBasket()
    {
        // Total is reached only once every pack is back in its trolley.
        // Keep those bodies and the saved basket intact until an actual edit.
        if (_tillState != TillState.Total) return;
        UiFoley.PlayWorld(this, _reviseButton.GlobalPosition, "ui_click");
        RestoreShopping();
        ShowTillIdle();
        _cardTime = 0;
        _card.Visible = false;
        Hint(_heldTrolley == null
            ? "Покупки в тележке. Возьмите её за ручку, чтобы изменить заказ."
            : "Добавьте товар с полки или верните последний из тележки.");
    }

    private void PressBelt()
    {
        if (_receiptSavePending) { Hint("Сохраняем предыдущую покупку…"); return; }
        if (_tillState is TillState.Paying or TillState.Running) return;
        _pressedTime = .14f;
        UiFoley.PlayWorld(this, _greenKey.GlobalPosition, "ui_click");
        if (_tillState == TillState.Total) { _ = PayAtTill(); return; }
        if (_tillState == TillState.Unloading)
        {
            _startAfterUnload = true;
            _beltButton.Prompt = _paymentRay.Prompt = "Лента запустится после выкладки";
            return;
        }
        if (_tillState == TillState.Loaded)
        {
            StartConveyor();
            return;
        }
        if (_basket.Count == 0) { Hint("Возьмите тележку и выберите товары на полках."); return; }
        if (_loadedTrolley is null || _loadedTrolley.Body.Position.DistanceTo(new Vector3(2.12f, 0, 3.07f)) > 2.35f)
        {
            Hint("Подкатите тележку к зелёной кнопке.");
            return;
        }
        // A new basket is not a checkpoint. Only a committed sale can replace
        // the previous paid receipt when its save still needs a retry.
        if (!_retrySaveOnReceipt) HideSlip();
        _returnItem.SetPresentationEnabled(false);
        // Lift the topmost pack first. Freeze only the simulation, keeping
        // every visible mesh exactly where the customer last saw it.
        _liftOrder = Enumerable.Range(0, _basket.Count)
            .OrderByDescending(i => _basket[i].Cargo.Bounds.End.Y).ToArray();
        for (int i = 0; i < _basket.Count; i++)
        {
            var pack = _basket[i].Pack;
            pack.Reparent(this, true);
            _liftStart[i] = pack.Transform;
        }
        StopBasketPhysics();
        _tillState = TillState.Unloading;
        _stageTime = _advance = 0;
        _liftIndex = _scanned = 0;
        _startAfterUnload = false;
        ShowTillIdle();
        _customerItem.Text = $"МИЛӘШ    •    {_basket.Count} ДАНӘ";
        _paymentStatus.Text = "ӘЗЕР";
        _divider.Position = new(1.445f,.913f,3.25f);
        _beltButton.Prompt = _paymentRay.Prompt = "Запустить после выкладки";
    }

    private void StartConveyor()
    {
        _tillState = TillState.Running;
        _scanStep = ScanStep.Advance;
        _stageTime = 0;
        _paymentStatus.Text = "ИСӘПЛӘҮ";
        _beltButton.Prompt = _paymentRay.Prompt = "Идёт сканирование";
        if (DisplayServer.GetName() != "headless") _beltDrive.Play();
    }

    private Transform3D BeltPose(int i, float advance)
    {
        var item = _basket[i];
        var size = item.Cargo.Size;
        var shape = MilashStock.Get(item.Id).Shape;
        bool flat = shape is "f" or "p" || item.Id is 18 or 22 or >=28 and <=33;
        var basis = new Basis(Vector3.Up, Mathf.Pi);
        if (flat) basis *= new Basis(Vector3.Right, -Mathf.Pi * .5f);
        var centre = new Vector3(FirstPackX() - i * Pitch + advance, .895f + .5f * (flat ? size.Z : size.Y), 3.25f);
        return new Transform3D(basis, centre).TranslatedLocal(-item.Cargo.Center);
    }

    private bool LiftPack(Purchase item, Transform3D source, Transform3D target, float dt)
    {
        var pivot = item.Cargo.Center;
        var a = source * pivot;
        var b = target * pivot;
        _stageTime += dt;
        float duration = .42f + .132f * a.DistanceTo(b) + Mathf.Min(.105f, MilashStock.Get(item.Id).Grams * .000066f);
        if (_stageTime >= duration)
        {
            _stageTime = 0;
            item.Pack.Transform = target;
            UiFoley.PlayWorld(this, item.Pack.GlobalPosition, item.Cargo.Sound, -28, 4, 1);
            return true;
        }
        // Clear the rim and the payment terminal before crossing the counter.
        // Rotate around the actual mesh centre, never its lower packaging seam.
        float t = _stageTime / duration;
        float across = Mathf.SmoothStep(.22f,.78f,t);
        var at = a.Lerp(b, across);
        float high = 1.24f + .5f * item.Cargo.Size.Length();
        at.Y = Mathf.Lerp(a.Y, high, Mathf.SmoothStep(0,.27f,t))
            + .043f * Mathf.Sin(Mathf.Pi * across)
            - (high - b.Y) * Mathf.SmoothStep(.73f,1,t);
        var orientation = source.Basis.Slerp(target.Basis, across);
        item.Pack.Transform = new Transform3D(orientation, at).TranslatedLocal(-pivot);
        return false;
    }

    private float FirstPackX() => 1.645f + (_basket.Count - 1) * Pitch;

    private void TickCheckout(double delta, FirstPersonController player, Vector3 localPlayer)
    {
        if (player.ModalOpen || player.VehicleControlled) return;
        var dt = (float)delta;
        MoveCart(dt, player, localPlayer);
        TickTillDevices(dt);
        if (_pressedTime > 0)
        {
            _pressedTime -= dt;
            _greenKey.Position = new(1.51f, _pressedTime > 0 ? .923f : .933f, 2.996f);
        }
        if (_flashTime > 0) { _flashTime -= dt; _scanFlash.Visible = _flashTime > 0; }
        if (_tillState == TillState.Unloading)
        {
            int index = _liftOrder[_liftIndex];
            if (!LiftPack(_basket[index], _liftStart[index], BeltPose(index, 0), dt)) return;
            if (++_liftIndex < _basket.Count) return;
            _tillState = TillState.Loaded;
            _beltButton.Prompt = _paymentRay.Prompt = "Запустить ленту";
            if (_startAfterUnload) StartConveyor();
            else Hint("Товары на ленте. Зелёная кнопка запускает сканирование.");
            return;
        }
        if (_tillState != TillState.Running) return;
        if (_scanStep == ScanStep.Return)
        {
            ReturnScannedPack(dt);
            return;
        }
        if (_scanStep == ScanStep.Read)
        {
            var item = _basket[_scanned];
            _stageTime += dt;
            SweepLaser(item, _stageTime / .245f);
            if (_stageTime < .245f) return;
            _scanFan.Visible = false;
            ((MeshInstance3D)item.Pack).MaterialOverlay = null;
            _scanFlash.Visible = true;
            _flashTime = .17f;
            _scanned++;
            _customerItem.Text = TillLine(item.Id);
            _customerTotal.Text = _bill.Text = _basket.Take(_scanned).Sum(row => ItemPrice(row.Id)) + " сум";
            if (DisplayServer.GetName() != "headless") _beep.Play();
            _scanStep = ScanStep.Return;
            _stageTime = 0;
            return;
        }
        float stop = ScanX - (FirstPackX() - _scanned * Pitch);
        _advance = Mathf.Min(stop, _advance + dt * .55f);
        _beltRubber.Uv1Offset = Vector3.Left * (_advance * _beltRubber.Uv1Scale.X);
        for (int i = 0; i < _beltSeams.Length; i++)
            _beltSeams[i].Position = new(1.35f + (.35f * i + _advance) % 1.75f, .8935f, 3.25f);
        _divider.Position = new(1.445f + _advance, .913f, 3.25f);
        for (int i = _scanned; i < _basket.Count; i++) _basket[i].Pack.Transform = BeltPose(i, _advance);
        if (_advance < stop) return;
        _beltDrive.Stop();
        _scanStep = ScanStep.Read;
        _stageTime = 0;
    }

    private void ReturnScannedPack(float dt)
    {
        int i = _scanned - 1;
        var item = _basket[i];
        var trolley = _loadedTrolley!.Body;
        // Return to the same cart, clear of the terminal and cashier.
        var centre = BasketSlot(i, BasketFloor + item.Cargo.Size.Y * .5f + .003f);
        var seat = new Transform3D(Basis.Identity, centre).TranslatedLocal(-item.Cargo.Center);
        if (!LiftPack(item, BeltPose(i,_advance), trolley.Transform * seat, dt)) return;
        item.Pack.Reparent(trolley, true);
        if (_scanned < _basket.Count)
        {
            StartConveyor();
            return;
        }
        // Re-enable contacts only after the last package has landed. No
        // queued body from the previous basket remains in the physics world.
        for (int index = 0; index < _basket.Count; index++)
        {
            var row = _basket[index];
            var cargo = AddBasketBody(row.Id, dropping: false, returnSlot: index)!;
            _basket[index] = row with { Cargo = cargo };
        }
        _paymentStatus.Text = "КАРТАНЫ КУЕГЫЗ";
        _tillState = TillState.Total;
        _beltButton.Prompt = _paymentRay.Prompt = $"Оплатить {BasketTotal()} сум";
        EnableRevision(true);
        Hint("Оплатите на терминале. Жёлтая кнопка рядом — изменить покупки.");
    }

    private async Task PayAtTill()
    {
        var generation = ++_tillGeneration;
        var session = _session;
        var ids = CartItems();
        var total = BasketTotal();
        _tillState = TillState.Paying;
        if (_retrySaveOnReceipt) _receiptRay.SetPresentationEnabled(false);
        EnableRevision(false);
        _cardTime = .71f;
        _paymentStatus.Text = "ТҮЛӘҮ";
        _beltButton.Prompt = _paymentRay.Prompt = "Проверка оплаты";
        RuntimeBridge.TillResult sale = default;
        try { sale = await BuyAsync(ids); }
        catch (Exception error) { GD.PushError($"Milash checkout: {error.Message}"); }
        if (!IsInstanceValid(this) || !IsInsideTree() || _tillGeneration != generation
            || !ReferenceEquals(session, _session)) return;
        if (!sale.Committed)
        {
            _tillState = TillState.Total;
            if (_retrySaveOnReceipt && _paperFeed >= 1f) _receiptRay.SetPresentationEnabled(true);
            _paymentStatus.Text = "КАБАТЛАГЫЗ";
            _beltButton.Prompt = _paymentRay.Prompt = $"Оплатить {total} сум";
            EnableRevision(true);
            Hint(sale.Reason ?? "Оплата не прошла. Повторите или измените покупки жёлтой кнопкой.");
            return;
        }
        ClearPurchases();
        RefreshStock([]);
        _customerItem.Text = "РӘХМӘТ!";
        _paymentStatus.Text = "ТҮЛӘНДЕ";
        _cardLeds.Visible = true;
        HideSlip();
        _retrySaveOnReceipt = !sale.Saved;
        _receiptRay.Prompt = sale.Saved ? "Забрать чек" : "Забрать чек и повторить сохранение";
        PrintSlip(ids, total);
        Hint(sale.Saved
            ? $"Оплачено {total} сум. Заберите чек у принтера."
            : $"Оплачено {total} сум. Автосохранение не удалось. Заберите чек, чтобы повторить сохранение.");
    }

    private void ClearPurchases()
    {
        StopBasketPhysics();
        foreach (var item in _basket) item.Pack.QueueFree();
        _basket.Clear();
        if (_loadedTrolley is not null && _loadedTrolley != _heldTrolley) _loadedTrolley.Handle.Prompt = "Взять тележку";
        _loadedTrolley = null;
        _returnItem.SetPresentationEnabled(false);
        RestoreShopping();
    }

    private void RestoreShopping()
    {
        EnableRevision(false);
        _tillState = TillState.Shopping;
        _beltButton.Prompt = _paymentRay.Prompt = "Выложить покупки на ленту";
        _divider.Position = new(1.445f, .913f, 3.25f);
    }

    private void ResetCheckout()
    {
        _tillGeneration++;
        ReleaseCart();
        ClearPurchases();
        HideSlip();
        ShowTillIdle();
        _cardTime = _flashTime = _pressedTime = _stageTime = 0;
        _cartHintShown = false;
        _scanFan.Visible = false;
        _card.Visible = false;
        _greenKey.Position = new(1.51f,.933f,2.996f);
        _beltDrive.Stop();
        _scanFlash.Visible = false;
        _beep.Stop();
        foreach (var cart in _trolleys) cart.Body.Transform = new(Basis.Identity, cart.Bay);
    }
}
