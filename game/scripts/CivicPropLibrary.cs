using Godot;

namespace Urman.Godot;

/// <summary>One imported mesh per object. Repeated props share their surfaces and textures.</summary>
internal static class CivicPropLibrary
{
    private static readonly Lazy<Dictionary<string, Mesh>> Models = new(Load);

    private static Dictionary<string, Mesh> Load()
    {
        const string path = "res://assets/models/act1/urman_civic_props.glb";
        var source = ResourceLoader.Load<PackedScene>(path).Instantiate();
        try
        {
            return source.FindChildren("*", "MeshInstance3D", true, false)
                .Cast<MeshInstance3D>().ToDictionary(m => m.Name.ToString(), m => m.Mesh);
        }
        finally { source.Free(); }
    }

    // Only the original square's proxies are eligible. Other rooms use the same box helper.
    public static Mesh? Fit(Node3D parent, string name, ref Vector3 size, ref Vector3 at, ref Vector3? rotation)
    {
        string key;
        switch (parent.Name.ToString())
        {
            case "OldSchool":
                key = name switch
                {
                    "HookRail" or "MuseumCase" => name,
                    _ when name.StartsWith("SmallCoat", StringComparison.Ordinal) => name,
                    _ when name.StartsWith("Hook", StringComparison.Ordinal) && size.X == .025f => "Hook",
                    _ when name.StartsWith("Medal", StringComparison.Ordinal) => name,
                    _ when name.StartsWith("GeraniumPot", StringComparison.Ordinal) => "GeraniumPot",
                    _ => ""
                };
                break;
            case "BlueMittenPair":
                key = name;
                break;
            case "Mannequin0": case "Mannequin1":
                key = name == "Torso" ? name + parent.Name.ToString()[^1] : name;
                break;
            case "HouseOfCulture":
                key = Club(name, ref size, ref at, ref rotation);
                break;
            default: return null;
        }
        return key.Length == 0 ? null : Models.Value.GetValueOrDefault(key);
    }

    private static string Club(string name, ref Vector3 size, ref Vector3 at, ref Vector3? rotation)
    {
        switch (name)
        {
            case "FlagPole" when size.Y == 2.8f: return at.X < 0 ? "Tatarstan" : "Russia";
            case "UprightPiano" when size.X == 1.5f:
            case "MicStand" when size.Y == 1.5f:
            case "MusicStand" when size.Y == .04f:
            case "TowelPrizes" when size.Y == .8f:
            case "CloakCounter" when size.X == 2.4f:
            case "EntryMat" when size.X == 2.2f:
                return name;
            case "ChandelierRod" when size == new Vector3(.03f, .4f, .03f):
            case "StageFront" when size == new Vector3(9.5f, .3f, .06f):
            case "StageValanceFringe" when size == new Vector3(8.8f, .03f, .03f):
            case "ClubAisleRunner" when size == new Vector3(.7f, .012f, 3.9f):
                return name;
            case "Speaker-1" or "Speaker1" when size == new Vector3(.6f, 1, .5f):
                // Leave the side curtains and wing walls clear.
                at.X = Mathf.Sign(at.X) * 2.78f;
                return "Speaker";
            case "InstrumentCases" when size.Z == 1.4f:
            case "KubyzCase" when size.Z == 1.1f:
                if (at.Z == 3f) at.Z = 1.84f;
                return name;
            case "Accordion" when size.X == .4f:
                rotation = new Vector3(0,200,0);
                return name;
            case "ArchiveScanner" when size.X == .45f:
                at.Y = .79f; // laminate top is at .74
                return name;
            // Keep the music chair clear of the booth and the sewing table clear of the counter.
            case "TicketBooth" when size.X == 1.4f:
                size.X = .88f;
                at.X = 7.16f;
                return name;
            case "SewingTable" when size.X == 1.3f:
            case "SewingMachine" when size.X == .5f:
                at.Z = .67f;
                rotation = new Vector3(0,180,0);
                return name;
            case "CoatRack" when size.X == 2.4f:
                size.X = 1.04f;
                at.X = -5.56f;
                return name;
            case "CostumeRack" when size.Z == 2.4f:
                at.X += .06f;
                size.Z = 1.54f;
                at.Z = 3.83f;
                return name;
            case "PropTrestle1" or "PropTrestle-1": return "PropTrestle";
            case "PropCrates1" or "PropCrates-1": return "PropCrates";
        }
        if (name.StartsWith("Costume", StringComparison.Ordinal) && size.Y == 1.1f)
        {
            at.X += .06f;
            at.Z = 3.83f + (at.Z - 3.875f) * .64f;
            return name;
        }
        if (name.StartsWith("Token", StringComparison.Ordinal) && size.X == .07f) return "Token";
        return "";
    }

    public static bool FurnishShelf(Node3D shelf, Vector3 size)
    {
        if (shelf.GetParent().Name != "OldSchool") return false;
        string key = shelf.Name.ToString() switch
        {
            "StaffBooks" when size == new Vector3(2.2f, 2, .32f) => "StaffBooks",
            "MuseumBooks" when size == new Vector3(2.1f, 1.9f, .32f) => "MuseumBooks",
            "ClassShelf_1–4 класс" when size == new Vector3(1.6f, 1.7f, .32f) => "ClassJunior",
            "ClassShelf_5–9 класс" when size == new Vector3(1.6f, 1.7f, .32f) => "ClassSenior",
            _ => ""
        };
        if (key.Length == 0) return false;
        if ((key is "ClassJunior" or "ClassSenior") && shelf.Position.Z == -4.4f)
            shelf.Position += Vector3.Back * .12f;
        shelf.AddChild(new MeshInstance3D { Name = key, Mesh = Models.Value[key] });
        return true;
    }

    public static void DressDesk(Node3D desk, string name, float height)
    {
        bool teacher = name.StartsWith("TeacherDesk_", StringComparison.Ordinal);
        bool pupil = name.StartsWith("PupilDesk_", StringComparison.Ordinal);
        if (!teacher && !pupil) return;
        bool notes = name.EndsWith("00", StringComparison.Ordinal) || name.EndsWith("21", StringComparison.Ordinal);
        if (pupil && !notes && !name.EndsWith("11", StringComparison.Ordinal)) return;
        string key = teacher ? "TeacherBooks" : notes ? "PupilNotes" : "PupilPencils";
        desk.AddChild(new MeshInstance3D
        {
            Name = key, Mesh = Models.Value[key],
            Position = new(teacher ? 0 : notes ? -.26f : .26f, height, 0),
            RotationDegrees = new(0,teacher ? 180 : 0,0)
        });
    }
}
