using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Urman.Godot;

public partial class MilashMarket : Node3D
{
    private enum TillState { Shopping, Loaded, Running, Total, Paying }
    private TillState _tillState;
    private InteractionTarget _beltButton = null!, _paymentRay = null!, _receiptRay = null!;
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

    private void HideSlip()
    {
        _feedMotor.Stop();
        _receipt.Visible = false;
        _receiptRay.SetPresentationEnabled(false);
    }

    private void PressBelt()
    {
        if (_tillState is TillState.Paying or TillState.Running) return;
        _pressedTime = .14f;
        UiFoley.PlayWorld(this, _greenKey.GlobalPosition, "ui_click");
        if (_tillState == TillState.Total) { _ = PayAtTill(); return; }
        if (_tillState == TillState.Loaded)
        {
            _tillState = TillState.Running;
            if (DisplayServer.GetName() != "headless") _beltDrive.Play();
            _paymentStatus.Text = "ИСӘПЛӘҮ";
            _beltButton.Prompt = _paymentRay.Prompt = "Идёт сканирование";
            return;
        }
        if (_basket.Count == 0) { Hint("Возьмите тележку и выберите товары на полках."); return; }
        if (_loadedTrolley is null || _loadedTrolley.Body.Position.DistanceTo(new Vector3(2.12f, 0, 3.07f)) > 2.35f)
        {
            Hint("Подкатите тележку к зелёной кнопке.");
            return;
        }
        HideSlip();
        _returnItem.SetPresentationEnabled(false);
        StopBasketPhysics();
        _tillState = TillState.Loaded;
        _advance = 0;
        _scanned = 0;
        ShowTillIdle();
        _customerItem.Text = $"МИЛӘШ    •    {_basket.Count} ДАНӘ";
        _paymentStatus.Text = "ӘЗЕР";
        for (int i = 0; i < _basket.Count; i++)
        {
            var pack = _basket[i].Pack;
            pack.Reparent(this, false);
            pack.RotationDegrees = new(0, 180, 0);
            pack.Position = new(FirstPackX() - i * Pitch, .895f, 3.25f);
        }
        _divider.Position = new(1.445f, .913f, 3.25f);
        _beltButton.Prompt = _paymentRay.Prompt = "Запустить ленту";
        Hint("Товары на ленте. Нажмите зелёную кнопку, чтобы запустить её.");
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
        if (_tillState != TillState.Running) return;
        _advance = Math.Min(ScanX - 1.645f, _advance + dt * .55f);
        _beltRubber.Uv1Offset = Vector3.Left * (_advance * _beltRubber.Uv1Scale.X);
        for (int i = 0; i < _beltSeams.Length; i++)
            _beltSeams[i].Position = new(1.35f + (.35f * i + _advance) % 1.75f, .8935f, 3.25f);
        _divider.Position = new(1.445f + _advance, .913f, 3.25f);
        for (int i = _scanned; i < _basket.Count; i++)
        {
            var p = _basket[i];
            var x = FirstPackX() - i * Pitch + _advance;
            p.Pack.Position = new(x, .895f, 3.25f);
            if (x < ScanX - .0001f) continue;
            p.Pack.Visible = false;
            _scanFlash.Visible = true;
            _flashTime = .17f;
            _scanned++;
            _customerItem.Text = TillLine(p.Id);
            _customerTotal.Text = _bill.Text = _basket.Take(_scanned).Sum(item => ItemPrice(item.Id)) + " ₽";
            if (DisplayServer.GetName() != "headless") _beep.Play();
        }
        if (_scanned != _basket.Count) return;
        _beltDrive.Stop();
        _paymentStatus.Text = "КАРТАНЫ КУЕГЫЗ";
        _tillState = TillState.Total;
        _beltButton.Prompt = _paymentRay.Prompt = $"Оплатить {BasketTotal()} ₽";
        Hint("Сумма на терминале. Подтвердите оплату.");
    }

    private async Task PayAtTill()
    {
        var generation = _tillGeneration;
        var ids = CartItems();
        var total = BasketTotal();
        _tillState = TillState.Paying;
        _cardTime = .71f;
        _paymentStatus.Text = "ТҮЛӘҮ";
        _beltButton.Prompt = _paymentRay.Prompt = "Проверка оплаты";
        bool paid = false;
        try { paid = await BuyAsync(ids); }
        catch (Exception error) { GD.PushError($"Milash checkout: {error.Message}"); }
        if (!IsInstanceValid(this) || !IsInsideTree() || _tillGeneration != generation) return;
        if (!paid)
        {
            _tillState = TillState.Total;
            _paymentStatus.Text = "КАБАТЛАГЫЗ";
            _beltButton.Prompt = _paymentRay.Prompt = $"Оплатить {total} ₽";
            Hint("Оплата не прошла. Попробуйте ещё раз.");
            return;
        }
        _customerItem.Text = "РӘХМӘТ!";
        _paymentStatus.Text = "ТҮЛӘНДЕ";
        _cardLeds.Visible = true;
        PrintSlip(ids, total);
        ClearPurchases();
        Hint($"Оплачено {total} ₽. Заберите чек у принтера.");
    }

    private void ClearPurchases()
    {
        StopBasketPhysics();
        foreach (var item in _basket) item.Pack.QueueFree();
        _basket.Clear();
        if (_loadedTrolley is not null && _loadedTrolley != _heldTrolley) _loadedTrolley.Handle.Prompt = "Взять тележку";
        _loadedTrolley = null;
        _returnItem.SetPresentationEnabled(false);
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
        _cardTime = _flashTime = _pressedTime = 0;
        _card.Visible = false;
        _greenKey.Position = new(1.51f,.933f,2.996f);
        _beltDrive.Stop();
        _scanFlash.Visible = false;
        _beep.Stop();
        foreach (var cart in _trolleys) cart.Body.Transform = new(Basis.Identity, cart.Bay);
    }
}
