using Godot;
using static Urman.Godot.RuralPropGeometry;
using static Urman.Godot.RuralPropMaterials;

namespace Urman.Godot;

public partial class Act1ConnectedWorld
{
    private static Node3D LessonGroup(Node3D owner, string name, Vector3 at, float yaw=0)
    {
        var n=new Node3D { Name=name,Position=at,RotationDegrees=new(0,yaw,0) };
        owner.AddChild(n);
        return n;
    }

    private const string LessonPrefix="urman.chapter1:local/square/school/english/";

    private InteractionTarget LessonAction(Node3D parent,string name,string prompt,Vector3 centre,Vector3 size)
    {
        var hit=FacilityTarget(name,LessonPrefix+name,prompt,parent,centre,size);
        hit.PresentationRepeatAvailable=()=>FacilityExteriorActive;
        // FacilityTarget may already have run _Ready before the local repeat
        // was attached, in particular during a staged arrival in the village.
        hit.SetPresentationEnabled(true);
        return hit;
    }

    private void LessonHint(string message)
    {
        if(GetTree().GetFirstNodeInGroup("player_controller") is FirstPersonController player)
            player.NotifyTraversal(message,(ulong)Math.Clamp(800+message.Length*62,2200,6200));
    }

    private void EnglishLesson(Node3D upper)
    {
        // A broad wall between the two arched cupboards, facing the writing board.
        var wall=LessonGroup(upper,"TravelWall",new(2.881f,1.81f,-1.03f),90);
        var oak=Surface("wood","81512c");
        var tack=Surface("brass");
        Block(wall,"Batten",new(2.462f,1.674f,.048f),new(.67f,0,.024f),oak);
        Block(wall,"Cork",new(2.414f,1.619f,.025f),new(.67f,0,.051f),Surface("plywood","bc875e"));
        Part(wall,"OurAutumn",new QuadMesh{Size=new(2.33f,1.553f)},new(.67f,0,.065f),SchoolPrint("autumn"));
        var map = new Vector3(-1.32f,0,.037f);
        Part(wall,"BritishIsles",new QuadMesh{Size=new(1.116f,1.674f)},map,SchoolPrint("isles"));
        foreach(int side in new[]{-1,1})
        {
            foreach(int corner in new[]{-1,1})
            {
                var p=new Vector3(.67f+side*1.133f,corner*.743f,.063f);
                Tube(wall,"Pin",p,p+Vector3.Back*.015f,.012f,tack,10);
            }
            var end=map+Vector3.Up*side*.835f;
            Tube(wall,"Roller",end-Vector3.Right*.61f,end+Vector3.Right*.61f,.026f,oak);
            Tube(wall,"String",map+new Vector3(side*.48f,.845f,0),map+new Vector3(0,1.09f,-.027f),.003f,Surface("cloth","90765a"),8);
        }
        Tube(wall,"Hook",new(-1.32f,1.09f,0),new(-1.32f,1.09f,.033f),.009f,tack);
        AutumnPostcards(wall);
        var reply=BackRowReply(upper.GetNode<Node3D>("PupilDesk_English_20"));
        PostcardCrossing(wall,map,reply);
        var memories=LessonGroup(upper,"ClassCollage",new(7.717f,1.87f,1.49f),-90);
        Block(memories,"Surround",new(1.59f,1.09f,.033f),new(0,0,.017f),oak);
        Part(memories,"PainlessAndCarefree",new QuadMesh{Size=new(1.524f,1.016f)},new(0,0,.035f),SchoolPrint("classpress"));
        SquareLook(memories,"ClassMemories","Read the dedication",new(0,0,.052f),new(1.51f,1.01f,.033f),
            "For our teacher, who always saved a seat for the late ones.");
        var desk=LessonGroup(upper,"ListeningStation",new(6.72f,.76f,1.20f),-90);
        var reader=LessonGroup(desk,"Elsewhere",new(.385f,0,.17f),-4);
        var exercise=LessonGroup(desk,"Workbook",new(-.417f,0,.169f),3);
        LessonBook(reader,false);
        LessonBook(exercise,true);
        Tube(desk,"TeacherPen",new(.02f,.006f,.242f),new(.048f,.006f,.101f),.005f,Surface("enamel","bd2c28"),12);
        Tube(desk,"PenCap",new(.02f,.006f,.242f),new(.028f,.006f,.202f),.006f,Surface("enamel","7a1717"),12);
        foreach(var (id,x) in new[]{("00",-.27f),("01",.21f),("11",-.23f),("20",.265f),("21",-.24f)})
        {
            var pupil=upper.GetNode<Node3D>("PupilDesk_English_"+id);
            if(id=="11") CivicPropLibrary.DressDesk(pupil,"PupilDesk_English_11",.74f);
            LessonBook(LessonGroup(pupil,"Study",new(x,.74f,.002f),x*21),x>0,id);
        }
        ListeningDesk(upper,desk);
    }

    private void ListeningDesk(Node3D upper,Node3D desk)
    {
        // Two recordings, one transport. Swapping the disc always stops the old take.
        var radio=LessonGroup(desk,"ListeningCD",new(-.403f,0,-.183f));
        var display=LessonRadio(radio);
        var audio=new AudioStreamPlayer3D {Name="Listening",Bus=AudioSettingsService.VoiceBus,
            UnitSize=3f, MaxDistance=10f,Position=new(0,.122f,.095f)};
        radio.AddChild(audio);
        var tracks=new[] { GD.Load<AudioStream>("res://assets/school18/october.wav"),
            GD.Load<AudioStream>("res://assets/school18/postcard.wav") };
        var play=LessonAction(radio,"CD","Play 01 · The Wrong Season",new(0,.136f,0),new(.496f,.273f,.239f));
        var disc=LessonGroup(desk,"JewelCase",new(-.051f,0,-.17f),-7);
        var discLabel=LessonCase(disc);
        var change=LessonAction(disc,"ChangeDisc","Load 02 · A Postcard Home",new(0,.03f,0),new(.16f,.06f,.164f));
        int track=0;
        bool playing=false;
        var watch=new Act1FacilityPresentation { Name="ClassroomAcoustics" };
        radio.AddChild(watch);
        watch.SetPhysicsProcess(false);
        string[] titles=["01 · The Wrong Season","02 · A Postcard Home"];
        void Refresh()
        {
            play.Prompt=playing ? "Stop" : "Play "+titles[track];
            display.Text=(playing ? "PLAY  " : "CD  ")+(track==0?"01":"02");
            display.Modulate=new Color(playing?"b6ffa2":"ffb65c");
            change.Prompt="Load "+titles[1-track];
            discLabel.Text=track==0?"02":"01";
        }
        void Stop()
        {
            playing=false;
            watch.SetPhysicsProcess(false);
            audio.Stop();
            Refresh();
        }
        // The school shares the village's visibility. A distance-only emitter
        // also plays on the ground floor directly beneath the teacher's desk.
        watch.Tick=delta=>
        {
            if(!FacilityExteriorActive || !radio.IsVisibleInTree() || LifePlayer() is not { } player)
            {
                Stop();
                return;
            }
            var p=upper.ToLocal(player.GlobalPosition);
            if(p.Y<-.2f || p.Y>SchoolPlan.Level || p.X<2.8f || p.X>7.8f ||
               p.Z < -SchoolPlan.HalfZ || p.Z>SchoolPlan.CorridorZ+1.1f)
            {
                Stop();
                return;
            }
            float target=p.Z<=SchoolPlan.CorridorZ+SchoolPlan.Partition*.5f ? 0f : -48f;
            audio.VolumeDb=Mathf.MoveToward(audio.VolumeDb,target,180f*(float)delta);
            if(audio.VolumeDb<=-48f) Stop();
        };
        audio.Finished+=Stop;
        radio.VisibilityChanged+=()=>{if(playing && !radio.IsVisibleInTree()) Stop();};
        play.PresentationRepeat=()=>
        {
            if(playing) { Stop(); return; }
            audio.Stream=tracks[track];
            audio.VolumeDb=0;
            audio.Play();
            playing=true;
            watch.SetPhysicsProcess(true);
            Refresh();
        };
        var resetAttempt=LessonSouvenirs(desk,()=>track);
        change.PresentationRepeat=()=>
        {
            UiFoley.PlayWorld(disc,disc.GlobalPosition,"button",-14,4f,1.3f);
            track=1-track;
            Stop();
            resetAttempt();
            LessonHint(track==0?"Which souvenir came home from spring?":"Choose two souvenirs. Where did I write the card, then where did I post it?");
        };
        Refresh();
    }

    private Action LessonSouvenirs(Node3D desk,Func<int> currentDisc)
    {
        Action[] award=[LessonPrize(desk,0,-.055f), LessonPrize(desk,1,-.198f)];
        bool written=false;
        string[] words=["Taxi","Postbox","Lamb","Boomerang","Maple leaf"];
        string[] hints=["My driver took a wrong turn. Look for his cab in the books by the window.","I posted my letter in England.",
            "A lamb slept beside me on a hill in Ireland.","I brought this back from Sydney.","I pressed this leaf in Canada in autumn."];
        var slides=new Action<bool>[words.Length];
        void Reset()
        {
            if(written) slides[2](false);
            written=false;
        }
        for(int i=0;i<5;i++)
        {
            int chosen=i;
            var token=LessonGroup(desk,words[i],new(.145f+i*.124f,0,-.152f),i==0?-9:i==4?9:0);
            LessonSouvenir(token,i);
            var choice=LessonAction(token,"Souvenir"+i,"Choose · "+words[i],new(0,.066f,0),new(.119f,.132f,.114f));
            slides[i]=SouvenirSlide(token,choice);
            choice.PresentationRepeat=()=>
            {
                int track=currentDisc();
                if(track==1 && chosen==2)
                {
                    written=true;
                    slides[2](true);
                    LessonHint("Ireland! Now, where did I post it?");
                    return;
                }
                slides[chosen](false);
                if(track==0 ? chosen==3 : written && chosen==1)
                {
                    Reset();
                    award[track]();
                    LessonHint(track==0?"October is spring in Australia. The two hemispheres have opposite seasons.":"From Ireland to England. You followed the letter all the way home.");
                }
                else if(written) LessonHint("The lamb is waiting. Where did I post the card?");
                else if(track==1 && chosen==1) LessonHint("That's where I posted it. Where did I write it first?");
                else LessonHint(hints[chosen]);
            };
        }
        return Reset;
    }

    private static Action<bool> SouvenirSlide(Node3D token,InteractionTarget choice)
    {
        var rest=token.Position;
        var local=token.GlobalTransform.AffineInverse()*choice.GlobalTransform;
        Tween? motion=null;
        void SetDepth(float z)
        {
            token.Position=new(rest.X,rest.Y,z);
            // Facility targets live under the village, outside the moving prop.
            choice.GlobalTransform=token.GlobalTransform*local;
        }
        return hold=>
        {
            if(motion is { } tween && tween.IsValid()) tween.Kill();
            var slide=Callable.From<float>(SetDepth);
            float front=rest.Z+.066f;
            if(hold && token.Position.Z>=front-.001f) { SetDepth(front); return; }
            motion=token.CreateTween().SetProcessMode(Tween.TweenProcessMode.Physics);
            if(token.Position.Z<front-.001f)
            {
                UiFoley.PlayWorld(token,token.GlobalPosition,"wood_tap",-20,3f,1.2f);
                motion.TweenMethod(slide,token.Position.Z,front,.18).SetTrans(Tween.TransitionType.Sine);
            }
            else SetDepth(front);
            if(!hold)
                motion.TweenMethod(slide,front,rest.Z,.27).SetDelay(.16).SetTrans(Tween.TransitionType.Sine);
        };
    }

    // The positions are measured on the full-bleed wall newspaper. Each
    // photograph inherits its own crop, separate card stock and reverse.
    private void AutumnPostcards(Node3D wall)
    {
        SquareLook(wall,"TravelPhotos","Read the heading",new(.67f,.635f,.086f),new(2.33f,.26f,.038f),
            "Five journeys. Always October. Which of my souvenirs came home from spring?");
        var ink=UrmanUiTheme.HandFont;
        var brass=Surface("brass");
        var cream=LessonPaper("fff5d9");
        var underlay=LessonPaper("ead7b4");
        var printSize=new Vector2(1024,682);
        var scale=new Vector2(2.33f,1.553f)/printSize;
        Card(0,new(29,122,324,221),"A yellow cab",
            "I said, “Turn left.”\nHe turned right.\nWe found a bookshop.\nYou know the rest.");
        Card(1,new(367,121,300,227),"England",
            "I posted your card\nin a little village.\nI had to stand on\ntiptoe to reach!");
        Card(2,new(685,124,320,225),"Ireland",
            "I wrote to you here.\nThat muddy mark\nin the corner?\nA lamb signed it too.");
        Card(3,new(135,361,330,244),"Sydney",
            "Spring in October!\nA purple flower fell\ninto my cup. I saved\nit for your book.");
        Card(4,new(552,362,338,244),"Canada",
            "I pressed a leaf\nin my book. Your\nmaple by the bench\nis just as lovely.");

        void Card(int id, Rect2 pixels, string title, string note)
        {
            var size=pixels.Size*scale;
            var at=(pixels.GetCenter()-printSize*.5f)*scale;
            var mount=new Vector3(.67f+at.X,-at.Y,.0665f);
            Part(wall,"Mount",new QuadMesh{Size=size},mount,underlay);
            var card=LessonGroup(wall,"AutumnCard"+id,mount+Vector3.Back*.006f);
            Block(card,"Stock",new(size.X,size.Y,.004f),Vector3.Zero,cream,.001f);
            var front=SchoolPrint("autumn");
            front.Uv1Scale=new(pixels.Size.X/printSize.X,pixels.Size.Y/printSize.Y,1);
            front.Uv1Offset=new(pixels.Position.X/printSize.X,pixels.Position.Y/printSize.Y,0);
            Part(card,"Photograph",new QuadMesh{Size=size},Vector3.Back*.0026f,front);
            var reverse=LessonGroup(card,"Reverse",Vector3.Forward*.0027f,180);
            var width=size.X*.5f;
            var height=size.Y*.5f;
            Part(reverse,"Postage",new QuadMesh{Size=new(.144f,.144f)},
                new(width-.097f,height-.104f,.001f),PostageStamp(id),new(0,0,id%2==0?4:-3));
            var pen=LessonPaper("af9682");
            for(int i=0;i<3;i++)
                Block(reverse,"Rule",new(.138f,.002f,.0006f),new(width-.10f,-.062f-.043f*i,0),pen,.0002f);
            var divider=width-.202f;
            Block(reverse,"Divider",new(.002f,size.Y-.088f,.0006f),new(divider,0,0),pen,.0002f);
            void Write(string text, float y, float lineHeight, string colour)
            {
                var span=ink.GetStringSize(text,fontSize:64).X;
                reverse.AddChild(new Label3D { Name="Letter",Text=text,Font=ink,FontSize=64,
                    PixelSize=Mathf.Min(lineHeight/64,(width+divider-.043f)/Mathf.Max(span,1)),
                    Position=new((divider-width)*.5f,y,.0013f), Shaded=true,DoubleSided=false,
                    OutlineSize=0,Modulate=new(colour) });
            }
            Write(title,.157f,.073f,"a33223");
            int row=0;
            foreach(var line in note.Split('\n')) Write(line,.068f-.065f*row++,.059f,"1c3659");
            Tube(card,"Tack",new(0,height-.024f,-.009f),new(0,height-.024f,.009f),.012f,brass,12);
            var action=LessonAction(wall,"Postcard"+id,"Turn over the photograph",
                mount+Vector3.Back*.018f,new(size.X,size.Y,.031f));
            bool turned=false;
            Tween? motion=null;
            action.PresentationRepeat=()=>
            {
                if (motion is not null && motion.IsValid() && motion.IsRunning()) return;
                turned=!turned;
                action.Prompt=turned ? "See the photograph" : "Turn over the photograph";
                UiFoley.PlayWorld(wall,card.GlobalPosition,"page",-12,4f,1.3f);
                motion=card.CreateTween();
                motion.TweenMethod(Callable.From<float>(u=>
                {
                    // Lift off the board so neither edge passes through the wall.
                    var angle=Mathf.Pi*u;
                    card.Position=mount+Vector3.Back*(.006f+Mathf.Sin(angle)*(width+.018f));
                    card.Rotation=new(0,angle,0);
                }),turned?0f:1f,turned?1f:0f,.49).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                if(turned) LessonHint(note.Replace('\n',' '));
            };
        }
    }

    private static StandardMaterial3D PostageStamp(int id)
    {
        var artwork=SchoolPrint("stamps");
        artwork.Uv1Scale=new(.321f,.477f,1);
        artwork.Uv1Offset=new(id%3/3f+.007f,id/3*.5f+.011f,0);
        return artwork;
    }

    // A separate bit of play on the relief map. Following the letter here
    // never answers the listening exercise or changes the CD in the player.
    private void PostcardCrossing(Node3D wall, Vector3 map, Node3D reply)
    {
        var route=LessonGroup(wall,"MailRoute",map+Vector3.Back*.007f);
        var ireland=new Vector3(-.278f,-.243f,.009f);
        var england=new Vector3(.272f,-.361f,.009f);
        var thread=Surface("cloth","a62025");
        var pin=Surface("brass");
        void Pin(Vector3 at, string colour)
        {
            Tube(route,"Needle",at-Vector3.Back*.012f,at+Vector3.Back*.021f,.005f,pin,10);
            Part(route,"Head",new SphereMesh {Radius=.02f,Height=.04f,RadialSegments=16,Rings=8},
                at+Vector3.Back*.022f,Surface("enamel",colour));
        }
        Pin(ireland,"f4ce79");
        Pin(england,"a62025");
        var letter=LessonGroup(route,"Letter",ireland+Vector3.Back*.018f);
        var paper=LessonPaper("fff6db");
        Block(letter,"Envelope",new(.185f,.117f,.004f),Vector3.Zero,paper,.0015f);
        Part(letter,"Stamp",new QuadMesh{Size=new(.058f,.058f)},new(.053f,.02f,.003f),PostageStamp(2));
        for(int i=0;i<3;i++)
            Block(letter,"Address",new(.067f-.009f*i,.002f,.0007f),new(-.032f,.001f-.014f*i,.0025f),
                LessonPaper("365b79"),.0002f);
        letter.Hide();

        const int steps=18;
        var path=new MeshInstance3D[steps];
        Vector3 Point(float t) => ireland.Lerp(england,t)+Vector3.Up*(.128f*4*t*(1-t));
        for (int i=0;i<steps;i++)
        {
            path[i]=Tube(route,"Thread",Point((float)i/steps),Point((i+1f)/steps),.004f,thread,8);
            path[i].Hide();
        }
        var start=LessonAction(route,"Hills","Write a postcard",new(-.278f,-.244f,.034f),new(.544f,.675f,.064f));
        var finish=LessonAction(route,"Village","Find the postbox",new(.277f,-.357f,.034f),new(.542f,.66f,.064f));
        SquareLook(route,"Islands","Read the map",new(0,.468f,.021f),new(1.09f,.74f,.037f),
            "The wind blows east across the Irish Sea. Can you follow my postcard?");
        bool written=false, delivered=false;
        Tween? crossing=null;
        void Reset()
        {
            crossing?.Kill();
            crossing=null;
            written=delivered=false;
            letter.Hide();
            foreach(var segment in path) segment.Hide();
            start.Prompt="Write a postcard";
            finish.Prompt="Find the postbox";
        }
        start.PresentationRepeat=()=>
        {
            UiFoley.PlayWorld(wall,start.GlobalPosition,"page",-12,4f,1.3f);
            if (written) { Reset(); return; }
            written=true;
            letter.Position=ireland+Vector3.Back*.018f;
            letter.RotationDegrees=new(0,0,8);
            letter.Show();
            start.Prompt="Put the postcard away";
            finish.Prompt="Post it in England";
            LessonHint("Dear class, a lamb is asleep on my coat. I may be here for a while.");
        };
        finish.PresentationRepeat=()=>
        {
            if (!written) { LessonHint("An empty postbox. Where did I write the card?"); return; }
            if (delivered) { Reset(); return; }
            delivered=true;
            start.Prompt=finish.Prompt="Unpin the thread";
            UiFoley.PlayWorld(wall,finish.GlobalPosition,"page",-12,4f,1.3f);
            crossing=route.CreateTween();
            crossing.TweenMethod(Callable.From<float>(u=>
            {
                letter.Position=Point(u)+Vector3.Back*.018f;
                letter.RotationDegrees=new(0,0,Mathf.Lerp(8f,-7f,u));
                for(int i=0;i<steps;i++) path[i].Visible=i<steps*u;
            }),0f,1f,1.15).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            crossing.TweenCallback(Callable.From(()=>
            {
                crossing=null;
                UiFoley.PlayWorld(wall,finish.GlobalPosition,"button",-14,3f,1.2f);
                // Leave a mark on the reply even after taking the thread down.
                if (!reply.Visible)
                {
                    reply.Show();
                    reply.CreateTween().TweenProperty(reply,"scale",Vector3.One,.24).From(Vector3.One*.05f);
                }
            }));
            LessonHint("Written in Ireland. Posted in England. Addressed to the back row.");
        };
    }

    // The reply can be found before playing either disc or tracing the crossing.
    // The unoccupied half of the back desk faces the aisle, beside the workbook.
    private Node3D BackRowReply(Node3D desk)
    {
        var card=LessonGroup(desk,"BackRowReply",new(-.306f,.74f,0),-92);
        var red=Surface("cloth","a62929");
        var cream=LessonPaper("fff6df");
        var face=SchoolPrint("reply");
        Block(card,"Back",new(.364f,.002f,.244f),new(0,.001f,0),red,.0006f);
        Block(card,"Lining",new(.354f,.001f,.236f),new(0,.0026f,0),cream,.0003f);
        var lid=LessonGroup(card,"Fold",new(0,.0056f,-.12f));
        Block(lid,"CardStock",new(.36f,.003f,.24f),new(0,0,.12f),cream,.001f);
        Part(lid,"Inside",new QuadMesh{Size=new(.357f,.238f)},new(0,-.0019f,.12f),face,new(90,0,0));
        var label=DiscoveryLabel(lid,"Address","For our teacher",new(-.031f,.002f,.125f),.00045f);
        label.Font=UrmanUiTheme.HandFont;
        label.Modulate=new("314673");
        label.RotationDegrees=new(-90,0,0);
        var postage=LessonGroup(lid,"SnowflakePostage",new(.127f,.0022f,.053f),-6);
        var stamp=SchoolPrint("stamps");
        // Frame the two cut-paper snowflakes on the classroom doors.
        stamp.Uv1Scale=new(.31f,.244f,1);
        stamp.Uv1Offset=new(.675f,.735f,0);
        Part(postage,"Snowflakes",new QuadMesh{Size=new(.083f,.043f)},Vector3.Zero,stamp,new(-90,0,0));
        postage.Hide();
        var ribbon=Surface("cloth","b62f33");
        for(int i=0;i<2;i++)
            Block(lid,"Ribbon",new(.008f,.00065f,.24f),new(-.155f+i*.014f,.002f,.12f),ribbon,.0002f);

        var action=LessonAction(card,"ReadReply","Read the back row’s reply",
            new(0,.021f,0),new(.366f,.042f,.249f));
        BindPaperReading(card,lid,action,new(.36f,.24f),face.AlbedoTexture,"Fold the card",2.35f,
            t=>lid.RotationDegrees=new(-113f*t,0,0));
        return postage;
    }

    private void BindPaperReading(Node3D book, Node3D lid, InteractionTarget action, Vector2 leafSize,
        Texture2D texture, string close, float speed, Action<float> pose, string closeSound="page",
        string? message=null)
    {
        var open=action.Prompt;
        var fold=new CollisionShape3D { Name="FoldedPageRay",
            Shape=new BoxShape3D { Size=new(leafSize.X,.012f,leafSize.Y) } };
        action.AddChild(fold);
        fold.Transform=action.GlobalTransform.AffineInverse()*lid.GlobalTransform
            *new Transform3D(Basis.Identity,Vector3.Back*(leafSize.Y*.5f));
        var view = new CanvasLayer { Name="Reading", Layer=2, Visible=false };
        book.AddChild(view);
        view.AddChild(new TextureRect
        {
            Texture=texture, ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,
            Size=new(900,600), MouseFilter=Control.MouseFilterEnum.Ignore
        });
        var watch = new Act1FacilityPresentation { Name="FollowPage" };
        book.AddChild(watch);
        watch.SetPhysicsProcess(false);
        bool opened=false, reading=false;
        float progress=0;
        watch.Tick=delta=>
        {
            progress=Mathf.MoveToward(progress,opened ? 1f : 0f,(float)delta*speed);
            float t=progress*progress*(3-2*progress);
            pose(t);
            // The standing half can also be clicked after looking away.
            fold.Transform=action.GlobalTransform.AffineInverse()*lid.GlobalTransform
                *new Transform3D(Basis.Identity,Vector3.Back*(leafSize.Y*.5f));
            if (reading && (!book.IsVisibleInTree() || !FacilityExteriorActive ||
                LifePlayer() is not {ModalOpen:false} player || player.PeekRayTarget()!=action))
                reading=false;
            view.Visible=reading && progress==1;
            if (view.Visible)
            {
                var size=GetViewport().GetVisibleRect().Size;
                var scale=Mathf.Min(size.X*.9f/900,size.Y*.69f/600);
                view.Scale=Vector2.One*scale;
                view.Offset=(size*new Vector2(.5f,.4f)-new Vector2(450,300)*scale).Round();
            }
            if (!reading && progress==(opened ? 1f : 0f)) watch.SetPhysicsProcess(false);
        };
        action.PresentationRepeat=()=>
        {
            opened=!opened;
            reading=opened;
            view.Visible=false;
            action.Prompt=opened ? close : open;
            watch.SetPhysicsProcess(true);
            UiFoley.PlayWorld(book,book.GlobalPosition,opened ? "page" : closeSound,-14,4f,1.3f);
            if (opened && message is not null) LessonHint(message);
        };
    }

    private static StandardMaterial3D LessonPaper(string tint) => new()
    {
        AlbedoTexture=GD.Load<Texture2D>("res://assets/textures/painterly/book_paper_fibers_v1_albedo.png"),
        AlbedoColor=new Color(tint), Roughness=.85f, Uv1Triplanar=true, Uv1Scale=Vector3.One*3f
    };

    private static string BookshopNote(string desk) => desk switch
    {
        "00" => "He turned right.\nA cat is asleep on a pile\nof books.\n\nHow do I get a job\nlike that?",
        "01" => "He turned right.\nThe ginger cat is asleep.\n\nMiss, if the shop closes\nat six, who wakes him up?",
        "11" => "Right. A sleeping cat.\n\nI tried reading in bed\nlike him. I woke up with\npage twelve on my cheek.",
        "20" => "He went right.\nThe cat is fast asleep.\n\nOur cat sleeps on my\nhomework. I have proof.",
        "21" => "He turned right.\nA cat. I call him Chapter.\n\nMiss wrote back,\n“Then the little one\nmust be Footnote.”",
        _ => throw new ArgumentOutOfRangeException(nameof(desk))
    };

    private void LessonBook(Node3D owner,bool workbook,string? pupil=null)
    {
        var cover=Surface("cloth",workbook?"fed7b5":"005657");
        var paper=LessonPaper("fff7de");
        Block(owner,"BackCover",new(.197f,.002f,.292f),new(0,.001f,0),cover,.0006f);
        Block(owner,"Leaves",new(.193f,.015f,.288f),new(0,.0095f,0),paper,.0008f);
        Tube(owner,"Binding",new(-.097f,.010f,-.146f),new(-.097f,.010f,.146f),.0096f,cover,16);
        var closed=LessonGroup(owner,"Cover",Vector3.Zero);
        Block(closed,"Board",new(.197f,.002f,.292f),new(0,.018f,0),cover,.0005f);
        Part(closed,"Illustration",new QuadMesh{Size=new(.196f,.291f)},new(0,.0192f,0),SchoolPrint(workbook?"workbook":"elsewhere",.42f),new(-90,0,0));
        bool story=pupil is not null;
        string art=story?"bookshop":workbook?"postcards":"spread";
        var open=LessonGroup(owner,"OpenBook",new(-.098f,0,0));
        Block(open,"InsideCover",new(.196f,.002f,.292f),new(-.098f,.001f,0),cover,.0005f);
        Block(open,"TurnedLeaves",new(.193f,.015f,.288f),new(-.097f,.0095f,0),paper,.0008f);
        Part(open,"Lesson",new QuadMesh{Size=new(.388f,.288f)},new(0,.02f,0),SchoolPrint(art),new(-90,0,0));
        var script=LessonGroup(open,"Transcript",new(0,.022f,0));
        Block(script,"Page",new(.388f,.001f,.288f),Vector3.Zero,paper,.0002f);
        string text=story?
            "THE WRONG TURN\n\nI asked the driver to turn\nleft. He turned right.\nThat was how I found\nthe bookshop.\n\nWhich way did he turn?\nWho is asleep in\nthe window?":workbook?
            "02   A POSTCARD HOME\n\nI wrote my card on a hill,\nwith a little white lamb\nasleep beside me.\n\nI crossed the sea before\nI found a red postbox.":
            "01   THE WRONG SEASON\n\nLook at our autumn photos.\nI took them all in October,\non different trips.\n\nIn Canada, I pressed\na red maple leaf between\nthe pages of my book.";
        string right=pupil is not null?BookshopNote(pupil):workbook?
            "Which picture shows where\nI wrote the card?\n\nAnd where did we post it?\n\nChoose two souvenirs,\nin the order of the journey.":
            "But in Sydney, purple flowers\nkept falling into my tea.\nI brought home a little\nwooden boomerang.\nAnd a question.\n\nWhy was it spring in Sydney\nwhen it was autumn\nback home?";
        foreach(int side in new[]{-1,1})
        {
            var words=DiscoveryLabel(script,"Text",side<0?text:right,new(side*.097f,.001f,0),.000177f);
            words.RotationDegrees=new(-90,0,0);
        }
        Block(open,"Gutter",new(.0018f,.001f,.288f),new(0,.023f,0),LessonPaper("d9bf9f"),.0003f);
        open.Hide();
        var target=story?"PupilBook"+pupil:workbook?"Workbook":"StudentBook";
        var prompt=story?"Read The Wrong Turn":workbook?"Open the workbook":"Open the book";
        var action=LessonAction(owner,target,prompt,
            new(0,.027f,0),new(.20f,.052f,.293f));
        var ray=action.GetNode<CollisionShape3D>("SurfaceRay");
        var footprint=(BoxShape3D)ray.Shape;
        var pageView=new CanvasLayer { Name="Reading", Layer=2, Visible=false };
        owner.AddChild(pageView);
        TextureRect? pageArt=null;
        int page=0;
        var watch=new Act1FacilityPresentation { Name="ReadingDistance" };
        owner.AddChild(watch);
        watch.SetPhysicsProcess(false);
        double offPage=0;

        void ShowPage(int next)
        {
            page=next;
            offPage=0;
            closed.Visible=page==0;
            open.Visible=page!=0;
            script.Visible=page==2;
            // Keep the entire open spread responsive, including the left page.
            ray.Position=page==0 ? Vector3.Zero : Vector3.Left*.098f;
            footprint.Size=new(page==0 ? .20f : .396f,.052f,.293f);
            action.Prompt=page switch
            {
                0=>prompt,
                1=>story?"Read the pencilled answer":"Read the transcript",
                _=>"Close the book"
            };
            pageArt??=LessonReadingView(pageView,workbook,text,right,art,story);
            pageArt.Visible=page==1;
            pageView.Visible=page!=0;
            watch.SetPhysicsProcess(page!=0);
        }
        void FitPage()
        {
            var viewport=GetViewport().GetVisibleRect().Size;
            var scale=Mathf.Min(viewport.X*.91f/960f,viewport.Y*.727f/720f);
            pageView.Scale=Vector2.One*scale;
            pageView.Offset=(viewport*new Vector2(.5f,.4f)-new Vector2(480,360)*scale).Round();
        }
        watch.Tick=delta=>
        {
            // Leave all movement and input with the player. Looking up puts the
            // book down and restores the ordinary prompt for the next object.
            if(!owner.IsVisibleInTree() || !FacilityExteriorActive
                || LifePlayer() is not {ModalOpen:false} player)
            {
                ShowPage(0);
                return;
            }
            // A step or a stance change can briefly take the ray off the paper.
            var focus=player.PeekRayTarget();
            offPage=focus==action ? 0 : offPage+delta;
            if(offPage>.14 || (offPage>0 && focus?.InteractionId.StartsWith(LessonPrefix,StringComparison.Ordinal)==true))
                ShowPage(0);
            else FitPage();
        };
        action.PresentationRepeat=()=>
        {
            FitPage();
            ShowPage((page+1)%3);
            UiFoley.PlayWorld(owner,owner.GlobalPosition,page==0?"book_close":"page",-14,4f,1.3f);
        };
    }

    private static TextureRect LessonReadingView(CanvasLayer layer,bool workbook,string text,string right,string art,bool story)
    {
        // The small 3D print remains on the desk. Use the same press artwork
        // and transcript at viewport resolution, independent of 3D render scale.
        void Strip(Vector2 pos,Vector2 size,string hex) =>
            layer.AddChild(new ColorRect {Position=pos,Size=size,Color=new(hex),MouseFilter=Control.MouseFilterEnum.Ignore});
        void Type(string copy,Font font,int size,Vector2 at,string colour,int height=0)
        {
            // Respect the gutter even when the handwriting font falls back.
            var lines=copy.Split('\n');
            float width=lines.Max(line=>font.GetStringSize(line,fontSize:size).X);
            if(width>395f) size=(int)(size*395f/width);
            while(height>0 && size>16 && (font.GetHeight(size)+5)*lines.Length>height) size--;
            var label=new Label {Text=copy,Position=at,MouseFilter=Control.MouseFilterEnum.Ignore};
            label.AddThemeFontOverride("font",font);
            label.AddThemeFontSizeOverride("font_size",size);
            label.AddThemeColorOverride("font_color",new Color(colour));
            label.AddThemeConstantOverride("line_spacing",5);
            layer.AddChild(label);
        }
        Strip(new(-5,9),new(978,727),"160e0680");
        Strip(new(-6,-5),new(972,736),workbook?"be603c":"164444");
        Strip(new(0,0),new(960,725),"d7bb8e");
        Strip(new(0,0),new(960,720),"fff5dc");
        var titleEnd=text.IndexOf('\n');
        Type(text[..titleEnd],UrmanUiTheme.DisplayFont,32,new(40,54),"184844");
        Type(story?"My answer":"Listening notes",UrmanUiTheme.HandBoldFont,43,new(521,42),"9a411f");
        foreach(int x in new[]{40,521}) Strip(new(x,109),new(395,3),"c96943");
        Type(text[(titleEnd+2)..],UrmanUiTheme.BodyFont,30,new(40,154),"243934",458);
        if(story)
        {
            Type(right,UrmanUiTheme.HandFont,34,new(521,154),"284469",381);
            Type("Try another desk.",UrmanUiTheme.HandBoldFont,32,new(521,546),"9a411f");
        }
        else Type(right,UrmanUiTheme.BodyFont,30,new(521,154),"243934",458);
        Type("Elsewhere",UrmanUiTheme.TitleFont,38,new(40,630),"87401d");
        Type(story?"Reading   /   The Wrong Turn":workbook?"Workbook   /   02":"Student’s Book   /   01",
            UrmanUiTheme.ItalicFont,25,new(521,642),"184844");
        var print=new TextureRect {Name="IllustratedPages",Texture=GD.Load<Texture2D>($"res://assets/school18/{art}.png"),
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize, Size=new(960,720),
            MouseFilter=Control.MouseFilterEnum.Ignore};
        layer.AddChild(print);
        Strip(new(467,0),new(26,720),"63452c0a");
        Strip(new(474,0),new(12,720),"63452c12");
        Strip(new(479,0),new(2,720),"63452c50");
        return print;
    }

    private static Label3D LessonRadio(Node3D radio)
    {
        var ink=Surface("rubber","252b33");
        var silver=Surface("metal","cac6bd");
        var shell=Surface("steel","464851");
        Block(radio,"Casing",new(.477f,.178f,.203f),new(0,.1f,0),shell,.036f);
        Block(radio,"Face",new(.462f,.161f,.063f),new(0,.097f,.076f),ink,.024f);
        foreach(int side in new[]{-1,1})
        {
            float x=.145f*side;
            Block(radio,"Foot",new(.073f,.018f,.119f),new(x,.009f,0),ink);
            Tube(radio,"Rim",new(x,.098f,.104f),new(x,.098f,.112f),.074f,silver,40);
            Tube(radio,"Cone",new(x,.098f,.112f),new(x,.098f,.116f),.069f,ink,40);
            Tube(radio,"Cap",new(x,.098f,.116f),new(x,.098f,.119f),.024f,shell,30);
            for(int i=-7;i<=7;i++)
            {
                float y=.0085f*i, dx=Mathf.Sqrt(.066f*.066f-y*y);
                Tube(radio,"Grille",new(x-dx,.098f+y,.12f),new(x+dx,.098f+y,.12f),.0014f,shell,6);
            }
            Tube(radio,"HandleArm",new(side*.199f,.151f,-.04f),new(side*.199f,.258f,-.04f),.012f,ink,12);
            Tube(radio,"Knob",new(side*.034f,.064f,.106f),new(side*.034f,.064f,.126f),.017f,silver,24);
            Block(radio,"Indicator",new(.002f,.01f,.002f),new(side*.034f,.075f,.126f),ink);
        }
        Tube(radio,"CarryGrip",new(-.209f,.258f,-.04f),new(.209f,.258f,-.04f),.014f,ink,16);
        Tube(radio,"Lid",new(0,.186f,-.009f),new(0,.194f,-.009f),.078f,ink,44);
        Tube(radio,"Top",new(0,.194f,-.009f),new(0,.195f,-.009f),.071f,shell,44);
        for(int i=-2;i<=2;i++)
            Block(radio,"Transport",new(.024f,.014f,.027f),new(i*.027f,.186f,.074f),i==0?Surface("enamel","e88e47"):silver,.003f);
        Block(radio,"Screen",new(.112f,.042f,.004f),new(0,.121f,.11f),Surface("rubber","10171b"),.001f);
        BatchSquareFurniture(radio,"english:radio");
        var display=DiscoveryLabel(radio,"ScreenText","",new(0,.121f,.113f),.000338f);
        display.Shaded=false;
        return display;
    }

    private static Label3D LessonCase(Node3D disc)
    {
        Block(disc,"Tray",new(.144f,.011f,.131f),new(0,.0055f,0),Surface("steel","304352"),.003f);
        var aluminium = new StandardMaterial3D { Metallic=.63f, Roughness=.26f, AlbedoColor=new("c7dded") };
        Tube(disc,"CompactDisc",new(0,.011f,0),new(0,.013f,0),.060f,aluminium,56);
        Tube(disc,"Label",new(0,.013f,0),new(0,.0134f,0),.051f,LessonPaper("d7e8d1"),48);
        Tube(disc,"Spindle",new(0,.0134f,0),new(0,.016f,0),.009f,Surface("steel","344749"));
        var series=DiscoveryLabel(disc,"Series","Elsewhere",new(0,.014f,-.023f),.000206f);
        series.RotationDegrees=new(-90,0,0);
        var n=DiscoveryLabel(disc,"Number","02",new(0,.014f,.025f),.00029f);
        n.RotationDegrees=new(-90,0,0);
        return n;
    }

    private Action LessonPrize(Node3D desk,int disc,float x)
    {
        var owner=LessonGroup(desk,disc==0?"PressedFlower":"AirMail",new(x,0,.15f),disc==0?-4:3);
        owner.Hide();
        Block(owner,"Bookmark",new(.1f,.0016f,.2f),new(0,.0008f,0),LessonPaper("fff6df"),.0005f);
        var face=SchoolPrint("bookmarks");
        face.Uv1Scale=new(.496f,.996f,1);
        face.Uv1Offset=new(.002f+disc*.5f,.002f,0);
        Part(owner,"Keepsake",new QuadMesh{Size=new(.1f,.2f)},new(0,.002f,0),face,new(-90,0,0));
        const string inspect="Look at the bookmark";
        var action=LessonAction(owner,"Bookmark"+disc,inspect,new(0,.011f,0),new(.106f,.022f,.205f));
        action.SetPresentationEnabled(false);
        var view=new CanvasLayer { Name="BookmarkDetail",Layer=2,Visible=false };
        owner.AddChild(view);
        var size=face.AlbedoTexture.GetSize();
        view.AddChild(new TextureRect
        {
            Size=new(360,720),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,MouseFilter=Control.MouseFilterEnum.Ignore,
            Texture=new AtlasTexture { Atlas=face.AlbedoTexture,FilterClip=true,
                Region=new Rect2(size*new Vector2(face.Uv1Offset.X,.002f),size*new Vector2(.496f,.996f)) }
        });
        var watch=new Act1FacilityPresentation { Name="ReadingDistance" };
        owner.AddChild(watch);
        watch.SetPhysicsProcess(false);
        void Read(bool show)
        {
            view.Visible=show;
            action.Prompt=show?"Put it down":inspect;
            watch.SetPhysicsProcess(show);
        }
        watch.Tick=_=>
        {
            if(!owner.IsVisibleInTree() || !FacilityExteriorActive ||
               LifePlayer() is not {ModalOpen:false} player || player.PeekRayTarget()!=action)
            {
                Read(false);
                return;
            }
            var viewport=GetViewport().GetVisibleRect().Size;
            var scale=Mathf.Min(viewport.X*.9f/360,viewport.Y*.73f/720);
            view.Scale=Vector2.One*scale;
            view.Offset=(viewport*new Vector2(.5f,.4f)-new Vector2(180,360)*scale).Round();
        };
        action.PresentationRepeat=()=>
        {
            Read(!view.Visible);
            UiFoley.PlayWorld(owner,owner.GlobalPosition,"page",-16,4f,1.3f);
        };
        return ()=>
        {
            // Each lesson leaves one keepsake, independent of the current disc.
            if(owner.Visible) return;
            owner.Show();
            action.SetPresentationEnabled(true);
            owner.CreateTween().TweenProperty(owner,"position:y",0f,.34).From(.076f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
            UiFoley.PlayWorld(owner,owner.GlobalPosition,"page",-14,4f,1.3f);
        };
    }

    private static void LessonSouvenir(Node3D owner,int index)
    {
        var wood=Surface("wood","ab7142");
        var black=Surface("rubber","191818");
        var brass=Surface("brass");
        Block(owner,"Foot",new(.113f,.01f,.091f),new(0,.005f,0),wood,.003f);
        if(index<4)
        {
            var photo=SchoolPrint("souvenirs");
            photo.Uv1Scale=new(.49f,.49f,1);
            photo.Uv1Offset=new(index%2*.5f+.005f,index/2*.5f+.005f,0);
            Block(owner,"Flashcard",new(.107f,.107f,.002f),new(0,.062f,-.047f),LessonPaper("f4e3bf"),.0005f,new(-16,0,0));
            Part(owner,"Picture",new QuadMesh{Size=new(.105f,.105f)},new(0,.0625f,-.0452f),photo,new(-16,0,0));
        }
        switch(index)
        {
            case 0:
                var yellow=Surface("enamel","ffbb1d");
                Block(owner,"Cab",new(.093f,.021f,.034f),new(0,.028f,.011f),yellow,.007f);
                Block(owner,"Windows",new(.053f,.017f,.03f),new(.003f,.044f,.011f),Surface("steel","41515b"),.006f);
                Block(owner,"Roof",new(.044f,.004f,.028f),new(.003f,.053f,.011f),yellow,.002f);
                Block(owner,"TaxiSign",new(.013f,.006f,.009f),new(0,.058f,.011f),brass,.001f);
                foreach(int s in new[]{-1,1})
                {
                    float x=s*.03f;
                    Tube(owner,"Tyres",new(x,.02f,-.009f),new(x,.02f,.031f),.01f,black,16);
                    Tube(owner,"Hub",new(x,.02f,.031f),new(x,.02f,.032f),.005f,brass,12);
                }
                break;
            case 1:
                Part(owner,"PillarBox",Lathe("lesson-post", [new(0,0),new(.021f,0),new(.021f,.007f),new(.017f,.009f),
                    new(.017f,.064f),new(.022f,.066f),new(.022f,.071f),new(.016f,.075f),new(0,.077f)],24),
                    new(0,.01f,.011f),Surface("enamel","d9261c"));
                Block(owner,"Slot",new(.021f,.004f,.004f),new(0,.064f,.027f),black,.001f);
                Block(owner,"Plate",new(.013f,.017f,.003f),new(0,.047f,.028f),brass,.001f);
                break;
            case 2:
                var glaze=Surface("ceramic","ffefd3");
                void Bead(string name,Vector3 centre,float radius,float height,Material m) =>
                    Part(owner,name,new SphereMesh{Radius=radius,Height=height,RadialSegments=16,Rings=8},centre,m);
                Bead("Fleece",new(0,.042f,.004f),.029f,.054f,glaze);
                Bead("Head",new(0,.054f,.027f),.016f,.042f,wood);
                foreach(int s in new[]{-1,1})
                {
                    Bead("Ear",new(.017f*s,.064f,.029f),.009f,.01f,wood);
                    Bead("Eye",new(.007f*s,.058f,.042f),.0025f,.005f,black);
                    foreach(float z in new[]{-.009f,.018f}) Tube(owner,"Leg",new(.016f*s,.01f,z),new(.016f*s,.036f,z),.006f,glaze,10);
                }
                break;
            case 3:
                foreach(int side in new[]{-1,1})
                {
                    Block(owner,"Wing",new(.063f,.006f,.015f),new(side*.023f,.014f,.008f),wood,.0029f,new(0,-side*33,0));
                    Block(owner,"Tip",new(.007f,.0064f,.0152f),new(side*.041f,.014f,.0197f),brass,.001f,new(0,-side*33,0));
                }
                break;
            case 4:
                Block(owner,"Sleeve",new(.103f,.002f,.083f),new(0,.011f,0),LessonPaper("ffefc9"),.0005f);
                var leaf=Surface("cloth","c13821");
                Vector2[] rim=[new(0,-35),new(7,-20),new(13,-24),new(12,-5),new(23,-15),new(22,-7),
                    new(36,-10),new(31,2),new(37,4),new(17,17),new(20,23),new(0,19)];
                using(var fan=new SurfaceTool())
                {
                    fan.Begin(Mesh.PrimitiveType.Triangles);
                    foreach(int s in new[]{-1,1})
                    for(int i=1;i<rim.Length;i++)
                    foreach(var p in new[]{Vector2.Zero,rim[s>0?i-1:i],rim[s>0?i:i-1]})
                    {
                        fan.SetUV(p*.01f);
                        fan.SetNormal(Vector3.Up);
                        fan.AddVertex(new(p.X*s*.001f,.0123f,p.Y*.001f));
                    }
                    Part(owner,"Maple",fan.Commit(),Vector3.Zero,leaf);
                }
                Tube(owner,"Stalk",new(0,.013f,-.028f),new(.002f,.013f,.036f),.0007f,wood,6);
                break;
        }
    }
}
