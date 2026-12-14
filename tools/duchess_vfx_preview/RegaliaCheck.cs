using System;
using System.Diagnostics;
using System.Reflection;
using Godot;
using NightMustStay.Core.Nodes.Vfx;

// Two viewports in the same frame share GPU clock state. Swap the order on the second pass.
public partial class RegaliaCheck : Node
{
    internal static Texture2D Texture;
    internal static readonly long[] Ticks = new long[2];
    private static readonly FieldInfo Age = typeof(DuchessSlashVfx).GetField("_age", BindingFlags.Instance|BindingFlags.NonPublic);
    private static readonly FieldInfo Echo = typeof(DuchessSlashVfx).GetField("_echo", BindingFlags.Instance|BindingFlags.NonPublic);
    private static readonly Vector2 Center = new(960,540);

    public override async void _Ready()
    {
        try
        {
            using var image = Image.LoadFromFile(ProjectSettings.GlobalizePath("res://../../duchess_assets/regalia.png"));
            Texture = ImageTexture.CreateFromImage(image);
            var views = new SubViewport[2];
            var frames=ProjectSettings.GlobalizePath("res://../../.tmp/duchess-arachne/frames/");
            DirAccess.MakeDirRecursiveAbsolute(frames);
            for(int i=0;i<2;i++)
            {
                views[i]=new SubViewport { Size=new(1920,1080), RenderTargetUpdateMode=SubViewport.UpdateMode.Always };
                AddChild(views[i]);
                RenderingServer.ViewportSetMeasureRenderTime(views[i].GetViewportRid(),true);
            }
            for(int k=0;k<22;k++)
            for(int order=0;order<2;order++)
            {
                int count=k==21?5:1;
                for(int version=0;version<2;version++)
                {
                    DuchessRegalia.Preview(version==0?null:Texture);
                    for(int j=0;j<count;j++)
                    {
                        Node2D node=k switch {
                            15 or 16=>new RegaliaSlash{Version=version},
                            17=>new RegaliaReverse{Version=version},
                            18 or 19 or 21=>new RegaliaDance{Version=version},
                            20=>new Node2D(),
                            _=>new RegaliaAttack{Version=version, AttackKind=(DuchessAttackVfx.Kind)k,Source=new(-370,45)}
                        };
                        if(k<17)node.Position=Center;
                        if(k==16)Echo.SetValue(node,true);
                        views[version^order].AddChild(node);
                        node.SetProcess(false);
                    }
                }
                var cpu=new double[2];
                var gpu=new double[2];
                for(int frame=-60;frame<120;frame++)
                {
                    float t=(frame+60)%60/60f;
                    foreach(var view in views)
                    for(int j=0;j<count;j++)
                    {
                        switch(view.GetChild(j))
                        {
                            case RegaliaAttack a: a.Seek(t); break;
                            case RegaliaReverse r: r.Seek(t); break;
                            case RegaliaDance w: w.Seek(t,k!=18,Center+new Vector2((j-(count-1)*.5f)*205,0)); break;
                            case RegaliaSlash s: Age.SetValue(s,t*.45f); s.QueueRedraw(); break;
                        }
                    }
                    Array.Clear(Ticks);
                    await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                    if(order==0 && k<20 && frame is -54 or -46 or -39 or -30 or -14)
                    {
                        for(int v=0;v<2;v++)
                        {
                            using var im=views[v].GetTexture().GetImage();
                            using var crop=im.GetRegion(k==17 ? new Rect2I(0,0,1920,1080) : new Rect2I(480,245,840,590));
                            if(crop.SavePng($"{frames}{(v==0?"old":"new")}-{k}-{frame+60}.png")!=Error.Ok)
                                throw new Exception("Cannot write preview frame");
                        }
                    }
                    if(frame<0) continue;
                    for(int v=0;v<2;v++)
                    {
                        cpu[v]+=Ticks[v]*1e6/Stopwatch.Frequency;
                        gpu[v]+=RenderingServer.ViewportGetMeasuredRenderTimeGpu(views[v^order].GetViewportRid())*1000;
                    }
                }
                for(int v=0;v<2;v++)
                {
                    GD.Print(FormattableString.Invariant($"BENCH,{(v==0?"old":"new")},{k},{cpu[v]/120:F3},{gpu[v]/120:F3}"));
                    foreach(var child in views[v].GetChildren()) { views[v].RemoveChild(child);child.Free(); }
                }
            }
            DuchessRegalia.Preview(Texture);
            var stage=views[0];
            foreach(var kind in Enum.GetValues<DuchessAttackVfx.Kind>())
                stage.AddChild(new DuchessAttackVfx{AttackKind=kind,Position=Center});
            stage.AddChild(new DuchessSlashVfx{Position=Center});
            stage.AddChild(new DuchessMidnightWaltzVfx());
            var layer=new CanvasLayer();stage.AddChild(layer);
            layer.AddChild(new DuchessReverseTimeVfx{CleanupLayer=true});
            var impact=new DuchessMidnightWaltzVfx();
            impact.Seek(0,true,Center);
            typeof(DuchessMidnightWaltzVfx).GetField("_manual",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(impact,false);
            stage.AddChild(impact);
            await ToSignal(GetTree().CreateTimer(3.5),SceneTreeTimer.SignalName.Timeout);
            if(stage.GetChildCount()!=0)throw new Exception("Regalia lifecycle leak");
            GD.Print("REGALIA_LIFECYCLE remaining=0");
            GetTree().Quit();
        }
        catch(Exception e) { GD.PrintErr(e);GetTree().Quit(1); }
    }
}
public partial class RegaliaSlash : DuchessSlashVfx
{
    public int Version;
    public override void _Draw()
    {
        DuchessRegalia.Preview(Version==0?null:RegaliaCheck.Texture);
        long start=Stopwatch.GetTimestamp();
        base._Draw();
        RegaliaCheck.Ticks[Version]+=Stopwatch.GetTimestamp()-start;
    }
}
public partial class RegaliaReverse : DuchessReverseTimeVfx
{
    public int Version;
    public override void _Draw()
    {
        DuchessRegalia.Preview(Version==0?null:RegaliaCheck.Texture);
        long start=Stopwatch.GetTimestamp();
        base._Draw();
        RegaliaCheck.Ticks[Version]+=Stopwatch.GetTimestamp()-start;
    }
}
public partial class RegaliaDance : DuchessMidnightWaltzVfx
{
    public int Version;
    public override void _Draw()
    {
        DuchessRegalia.Preview(Version==0?null:RegaliaCheck.Texture);
        long start=Stopwatch.GetTimestamp();
        base._Draw();
        RegaliaCheck.Ticks[Version]+=Stopwatch.GetTimestamp()-start;
    }
}
public partial class RegaliaAttack : DuchessAttackVfx
{
    public int Version;
    public override void _Draw()
    {
        DuchessRegalia.Preview(Version==0?null:RegaliaCheck.Texture);
        long start=Stopwatch.GetTimestamp();
        base._Draw();
        RegaliaCheck.Ticks[Version]+=Stopwatch.GetTimestamp()-start;
    }
}
