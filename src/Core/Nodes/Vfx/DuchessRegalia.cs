using System;
using Godot;
using Kind = NightMustStay.Core.Nodes.Vfx.DuchessAttackVfx.Kind;

namespace NightMustStay.Core.Nodes.Vfx;

// The model stays in design/. Each draw uses one region of a shared, immutable atlas.
internal static class DuchessRegalia
{
    internal const string Path = "res://duchess_assets/regalia.png";
    private static Texture2D _atlas;
    private static AtlasTexture _trail;
    internal static Texture2D TrailDial => Available
        ? _trail ??= new AtlasTexture { Atlas = _atlas, Region = new Rect2(1,1,382,382), FilterClip = true }
        : null;
    private static bool _checked;
    internal static bool Available
    {
        get
        {
            if (!_checked)
            {
                _checked = true;
                if (ResourceLoader.Exists(Path)) _atlas = GD.Load<Texture2D>(Path);
            }
            return _atlas != null;
        }
    }
    internal static void Preview(Texture2D atlas) { _atlas = atlas; _checked = true; }

    private enum Motif { Dial, Burst, Blade, Bolt, Bow, Moon, Sweep, Storm, Dance, Sun, Ring, Spiral, WaltzHit, Ray, Hand, Hook }
    private static readonly Color Frost = new("B1EFFF"), Amber = new("FFD278"), Pearl = new("FFF8EA"),
        Rose = new("FF426B"), Aqua = new("67FFE3"), Silver = new("E2EFFF");
    private static float Ease(float from,float to,float t)
    {
        float u = Math.Clamp((t-from)/(to-from),0,1);
        return u*u*(3-2*u);
    }

    private static void Stamp(Node2D node, Motif tile, Vector2 at, float w, float h, float angle, Color color, float opacity, float facing=1)
    {
        if (opacity < .004f || w < .25f || h < .25f) return;
        color.A = Math.Min(1, opacity);
        node.DrawSetTransform(new Vector2(at.X*facing,at.Y), angle*facing, new Vector2(facing,1));
        int i=(int)tile;
        node.DrawTextureRectRegion(_atlas,new Rect2(-w*.5f,-h*.5f,w,h),
            new Rect2(i%4*384+1,i/4*384+1,382,382),color);
    }

    private static void Needle(Node2D node,Vector2 origin,float angle,float length,Color color,float alpha)
    {
        Stamp(node,Motif.Hand,origin+Vector2.FromAngle(angle)*length*.43f,length*1.12f,Math.Max(25,length*.32f),angle,color,alpha);
    }

    private static void Hit(Node2D node,float t,float start,Color tint)
    {
        if(t<start) return;
        float u=(t-start)/(1-start), spread=Ease(0,.63f,u);
        float a=1-Ease(.12f,1,u);
        float r=52+180*spread;
        Stamp(node,Motif.Burst,Vector2.Zero,r,r,.31f+.24f*u,tint,a);
        Stamp(node,Motif.Ring,Vector2.Zero,r*.72f,r*.72f,-u,tint,a*(1-u)*.72f);
        Stamp(node,Motif.Ray,Vector2.Zero,240-165*u,56*(1-u),-.31f,Pearl,a);
    }

    internal static void Attack(Node2D node,Kind kind,Vector2 source,float t)
    {
        float a=Ease(0,.055f,t)*(1-Ease(.58f,1,t));
        float face=source.X>0 ? -1:1;
        if(kind is Kind.Clock or Kind.OpeningMoment)
        {
            bool watch=kind==Kind.Clock;
            float stop=watch?.48f:.3f;
            float dial=a*(1-Ease(stop,stop+.13f,t));
            float h=watch?168:218;
            if(watch)
            {
                Stamp(node,Motif.Ring,new(-120,-26),81,174,-.26f,Silver,dial*.68f);
                Stamp(node,Motif.Ring,new(0,-86),34,34,0,Pearl,dial);
            }
            Stamp(node,Motif.Dial,Vector2.Zero,222,h,0,watch?Silver:Amber,dial);
            Needle(node,Vector2.Zero,-1.57f-(1-Ease(0,stop,t))*5,72,Pearl,dial);
            Needle(node,Vector2.Zero,-2.6f-t,46,Amber,dial);
            float u=Ease(stop,.96f,t);
            if(t>=stop)
            {
                Stamp(node,watch?Motif.Burst:Motif.Ring,Vector2.Zero,180+340*u,140+125*u,t,watch?Frost:Amber,a);
                if(!watch) Stamp(node,Motif.Ring,Vector2.Zero,230+340*u,80+114*u,0,Pearl,a);
            }
            Hit(node,t,stop,watch?Frost:Amber);
            return;
        }
        if(kind==Kind.SilverStorm)
        {
            for(int j=0;j<3;j++)
            {
                float s=Ease(.03f+j*.05f,.38f+j*.05f,t);
                Stamp(node,Motif.Storm,new(0,(j-1)*60),s*(476-33*j),140+j*16,(j-1)*.18f+.24f*(1-s),Silver,a);
            }
            Hit(node,t,.38f,Silver);
            return;
        }
        if(kind is Kind.Slicer or Kind.GreatCaria or Kind.Greatsword or Kind.Piercer or Kind.LorettaSlash)
        {
            bool thrust=kind==Kind.Piercer, hook=kind==Kind.LorettaSlash;
            float reach=kind switch { Kind.Slicer=>145, Kind.GreatCaria=>270, Kind.LorettaSlash=>240, _=>220 };
            float u=Ease(.025f,hook?.42f:thrust?.38f:kind==Kind.Slicer?.32f:.5f,t);
            float angle=kind switch {Kind.Piercer=>0, Kind.GreatCaria=>-2.2f+3.1f*u, Kind.Greatsword=>-1.9f+3.5f*u,
                Kind.LorettaSlash=>-2.3f+3.4f*u,_=>-1.4f+2*u};
            Vector2 pivot=thrust?new(-240+230*u,0):hook?new(-75,45):new(-110,65);
            if(!thrust)
                Stamp(node,Motif.Sweep,pivot,reach*2.34f,reach*2.15f,angle,Frost,a*u,face);
            else
                Stamp(node,Motif.Ray,pivot,300,38,0,Frost,a,face);
            Stamp(node,hook?Motif.Hook:Motif.Blade,pivot+Vector2.FromAngle(angle)*reach*.33f,
                reach*1.44f,hook?188:kind==Kind.GreatCaria?145:92,angle,Silver,a,face);
            Hit(node,t,hook?.42f:.3f,Frost);
            return;
        }
        float flight=Ease(.04f,.36f,t);
        Vector2 tip=source*(1-flight);
        float dir=(-source).Angle();
        Vector2 axis=Vector2.FromAngle(dir);
        Color tint=kind switch {Kind.DeathBlade=>Rose, Kind.GoldenBlade or Kind.Sacred=>Amber,
            Kind.Miquella=>new Color("FFF0B0"), _=>Frost};
        float trail=a*(1-Ease(.36f,.68f,t));
        Stamp(node,Motif.Ray,(source+tip)*.5f,source.DistanceTo(tip),26,dir,tint,trail*.67f);
        if(kind is Kind.Greatbow or Kind.Mastery)
        {
            Stamp(node,Motif.Bow,source,140,350,dir,Silver,trail);
            int count=kind==Kind.Mastery?4:1;
            for(int i=0;i<count;i++)
            {
                Vector2 offset=axis.Orthogonal()*((i-(count-1)*.5f)*41*(1-flight));
                Stamp(node,Motif.Bolt,tip+offset-axis*76,164,51,dir,Frost,a);
            }
        }
        else if(kind==Kind.Glintblade)
            Stamp(node,Motif.Blade,tip-axis*72,154,67,dir,Silver,a);
        else if(kind is Kind.DeathBlade or Kind.GoldenBlade)
        {
            Stamp(node,Motif.Moon,tip,154,213,dir,tint,a);
            Stamp(node,Motif.Moon,tip-axis*14,112,171,dir,kind==Kind.DeathBlade?new Color("5D153F"):Pearl,a*.85f);
        }
        else
        {
            float r=kind==Kind.Sacred?155:117;
            Stamp(node,kind==Kind.Sacred?Motif.Ring:Motif.Sun,tip,r,r,t*4,tint,a);
            Stamp(node,Motif.Ring,tip,r*.62f,r*.62f,-t*3,Pearl,a);
        }
        Hit(node,t,.36f,tint);
    }

    internal static void Slash(Node2D node,float t,bool echo)
    {
        float a=1-t;
        Stamp(node,Motif.Ray,Vector2.Zero,240+90*t,65-39*t,-.66f+.2f*t,Silver,a);
        if(!echo) return;
        Stamp(node,Motif.Ray,new(0,24),220+80*t,45,-.63f,Frost,a);
        Stamp(node,Motif.Storm,Vector2.Zero,78+126*t,64+115*t,t*2,Frost,a);
    }

    internal static void Waltz(Node2D node,Vector2 focus,Vector2 ground,float t,bool impact)
    {
        if(impact)
        {
            float a=1-Ease(.27f,.96f,t), r=251+124*Ease(0,.78f,t);
            Stamp(node,Motif.WaltzHit,focus,r*1.15f,r*.85f,-.36f+3.7f*t,Colors.White,a);
            Stamp(node,Motif.Ray,focus,382,88,-.57f,Pearl,1-Ease(.05f,.29f,t));
            return;
        }
        float alpha=Ease(0,.18f,t)*(1-Ease(.94f,1.07f,t)), close=Ease(.78f,1,t);
        float radius=127+45*(1-Ease(0,.74f,t))-28*close;
        Vector2 c=focus+Vector2.Up*18;
        Stamp(node,Motif.Dial,c,radius*2.3f,radius*2.3f,0,Amber,alpha);
        Needle(node,c,-1.57f-2.1f*(1-Ease(.06f,.94f,t)),radius*.9f,Pearl,alpha);
        Stamp(node,Motif.Dance,ground,360+128*close,92,.06f*MathF.Sin(t*Mathf.Tau),Aqua,alpha);
        for(int i=0;i<3;i++)
        {
            float beat=Ease(.08f+i*.27f,.19f+i*.27f,t);
            float angle=i*Mathf.Tau/3+.51f;
            Stamp(node,Motif.Hand,ground+Vector2.FromAngle(angle)*new Vector2(130+46*close,30),55,24,angle+1.17f,Amber,beat*alpha);
        }
    }

    internal static void Rewind(Node2D node,Vector2 size,float t)
    {
        const float cue=DuchessReverseTimeVfx.RewindCue/DuchessReverseTimeVfx.Lifetime;
        float a=Ease(0,.1f,t)*(1-Ease(.72f,1,t)), u=Ease(cue,.94f,t), swell=Ease(.04f,.5f,t);
        float unit=Math.Min(size.X/1440,size.Y/960);
        Vector2 center=size*new Vector2(.5f,.46f);
        float turn=-Math.Min(t,cue)*5.3f+u*3.6f;
        float r=(70+swell*size.Length()*.52f)*(1-u*.83f);
        float dial=(105+65*swell)*(1-u*.4f)*unit;
        Stamp(node,Motif.Spiral,center,r*2,r*1.54f,turn,Frost,a*.68f);
        Stamp(node,Motif.Dial,center,dial*2.3f,dial*2.3f,-t*4,Silver,a);
        Needle(node,center,-t*5+1,dial*.61f,Pearl,a);
        Needle(node,center,turn,dial*.91f,Aqua,a);
        if(u<=0)return;
        Vector2 pile=size*new Vector2(.055f,.9f),discard=size*new Vector2(.94f,.9f),energy=size*new Vector2(.13f,.86f);
        Return(node,discard,pile,u,a,unit);
        Return(node,center,energy,u,a,unit);
        Stamp(node,Motif.Ring,energy,58*unit,58*unit,0,Aqua,a);
    }
    private static void Return(Node2D node,Vector2 from,Vector2 to,float u,float a,float unit)
    {
        Vector2 d=(to-from)*u;
        Stamp(node,Motif.Ray,from+d*.5f,d.Length(),56*unit,d.Angle(),Frost,a);
        Stamp(node,Motif.Burst,from+d,86*unit,86*unit,u,Aqua,a);
    }
}
