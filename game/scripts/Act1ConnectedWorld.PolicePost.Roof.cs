using Godot;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private void BuildPoliceRoof(Node3D room)
    {
        // Closed primitive slopes have correct outside winding and real thickness.
        room.GetNode<MeshInstance3D>("Roof").Visible=false;
        // Retire the old roof and its snow together: their different pitch
        // otherwise cuts through the replacement roof and gable.
        room.GetNode<MeshInstance3D>("RoofSnow").Visible=false;
        var slope=Mathf.Atan2(2.0f,6.4f);
        foreach(var sign in new[]{-1f,1f})
        {
            var rotation=new Vector3(0,0,-sign*slope);
            var roof=FacilitySolid(room,"PoliceMetalRoof"+sign,new(Mathf.Sqrt(6.4f*6.4f+4),.12f,9.8f),
                new(sign*3.2f,4.1f,0),"626b6b","roof_metal",rotation);
            roof.MaterialOverride=RuralPropMaterials.Surface("steel","80534a");
            // One folded sheet mesh per roof, with snow held between the ribs.
            // Start below the ridge and vary the melt line along each eave.
            var plane = Basis.FromEuler(rotation);
            var centre = new Vector3(sign * 3.2f, 4.1f, 0);
            using var ribs = new SurfaceTool();
            ribs.Begin(Mesh.PrimitiveType.Triangles);
            using var snow = new SurfaceTool();
            snow.Begin(Mesh.PrimitiveType.Triangles);
            const int bays = 18;
            const float pitch = 9.8f / bays;
            var run = Mathf.Sqrt(6.4f * 6.4f + 4);
            for (var i = 0; i < bays; i++)
            {
                var z = -4.9f + pitch * (i + .5f);
                WorkshopMember(ribs, centre + plane * new Vector3(0, .076f, z - pitch / 2),
                    new(run, .036f, .022f), plane);
                if (!VillageSeason.Winter) continue;
                var bare = .31f + .13f * Mathf.Sin(i * .83f + sign) + .061f * Mathf.Cos(i * 2.4f);
                var depth = .06f + .014f * Mathf.Cos(i * .76f);
                var offset = new Vector3(sign * (.105f - bare) / 2, .066f + depth / 2, z);
                WorkshopMember(snow, centre + plane * offset,
                    new(run - bare - .105f, depth, pitch), plane, .016f);
            }
            RuralPropGeometry.Part(room, "PoliceRoofStandingSeams" + sign, ribs.Commit(),
                Vector3.Zero, RuralPropMaterials.Surface("steel", "70443c"));
            if (VillageSeason.Winter)
                RuralPropGeometry.Part(room, "PoliceRoofSnow" + sign, snow.Commit(),
                    Vector3.Zero, PainterlyMaterialLibrary.ForColor("dce3de", "snow_roof"));
            var fascia=AddVisualBox(room,"PoliceEaveFascia"+sign,new(.10f,.20f,9.8f),new(sign*6.38f,3.10f,0),"ddd7c4","wood_painted_trim");
            fascia.MaterialOverride=RuralPropMaterials.Surface("steel","d8d3c3");
        }
        var ridge=AddVisualBox(room,"PoliceRoofRidgeCap",new(.26f,.10f,9.94f),new(0,5.17f,0),"80534a","metal");
        ridge.MaterialOverride=RuralPropMaterials.Surface("steel","80534a");
        using var st=new SurfaceTool();st.Begin(Mesh.PrimitiveType.Triangles);
        foreach(var sign in new[]{-1f,1f})
        {
            var a=new Vector3(-6.025f,3.0f,sign*4.515f);var b=new Vector3(6.025f,3.0f,sign*4.515f);var c=new Vector3(0,5.1f,sign*4.515f);
            foreach(var face in new[]{new[]{a,c,b},new[]{a,b,c}})
            {
                st.SetNormal((face[2]-face[0]).Cross(face[1]-face[0]).Normalized());
                foreach(var v in face){st.SetUV(new(v.X/2,v.Y/2));st.AddVertex(v);}
            }
        }
        st.Index();room.AddChild(new MeshInstance3D{Name="PoliceGableInfill",Mesh=st.Commit(),
            MaterialOverride=PoliceExteriorBrickMaterial()});
    }
}
