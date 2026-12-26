using Godot;
using Voidwright;
using System.Globalization;

public partial class Atlas : Node2D
{
    readonly LineEdit seed=new(){Text="42"}, count=new(){Text="500"}, spacing=new(){Text="12"}, arms=new(){Text="4"};
    readonly OptionButton shape=new();
    readonly Label info=new(){AutowrapMode=TextServer.AutowrapMode.WordSmart};
    readonly Color mint=new("65e0c2"), pale=new("e5efff"), dim=new("94aac6");
    Map? map;
    int selected=-1;
    bool lanes=true;
    Vector2 pan;
    float zoom=1;
    Vector2 Size=>GetViewportRect().Size;
    Vector2 Center=>new((Size.X+270)/2,Size.Y/2);
    float ScaleFactor=>Math.Min(Size.X-300,Size.Y-120)/2000*zoom;
    Vector2 Pos(StarSystem s)=>Center+pan+new Vector2((float)s.X,(float)s.Y)*ScaleFactor;

    public override void _Ready()
    {
        GetWindow().MinSize=new Vector2I(930,690);
        var panel=new ColorRect{Color=new("101d31"),Size=new(270,3000)};
        AddChild(panel);
        var ui=new VBoxContainer{Position=new(22,22),CustomMinimumSize=new(226,0)};
        ui.AddThemeConstantOverride("separation",9);
        panel.AddChild(ui);
        void Title(string text,int size,Color c)
        {
            var label=new Label{Text=text};
            label.AddThemeFontSizeOverride("font_size",size);
            label.AddThemeColorOverride("font_color",c);
            ui.AddChild(label);
        }
        void Field(string name,Control control)
        {
            var row=new HBoxContainer();
            ui.AddChild(row);
            row.AddChild(new Label{Text=name,CustomMinimumSize=new(90,0)});
            control.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;
            row.AddChild(control);
        }
        void ActionButton(string name,Action f)
        {
            var button=new Button{Text=name};
            button.Pressed+=f;
            ui.AddChild(button);
        }
        Title("VOIDWRIGHT",26,pale);
        Title("GALAXY LAB    /    01",13,mint);
        shape.AddItem("Spiral"); shape.AddItem("Ellipse");
        Field("Seed",seed); Field("Systems",count); Field("Shape",shape);
        Field("Spacing",spacing); Field("Arms",arms);
        ActionButton("Generate",Generate);
        ActionButton("Random seed",()=>{seed.Text=Random.Shared.Next().ToString();Generate();});
        ActionButton("Toggle lanes",()=>{lanes=!lanes;QueueRedraw();});
        ActionButton("Fit galaxy",Fit);
        Title("INSPECTOR",14,mint);
        ui.AddChild(info);
        GetViewport().SizeChanged+=QueueRedraw;
        Generate();
        if(OS.GetCmdlineUserArgs().Contains("--smoke"))
        {
            if(map==null) throw new Exception("Generation failed");
            Checks.Validate(map);
            GD.Print($"Atlas OK {map.Systems.Length} stars / {map.Lanes.Length} lanes");
        }
    }
    void Fit(){pan=Vector2.Zero;zoom=1;QueueRedraw();}
    void Generate()
    {
        try
        {
            map=Generator.Create(new(int.Parse(seed.Text),int.Parse(count.Text),shape.Selected==0?"spiral":"ellipse",
                double.Parse(spacing.Text,NumberStyles.Float,CultureInfo.InvariantCulture),int.Parse(arms.Text)));
            selected=-1;
            info.Text="Select a star to inspect its properties.";
            Fit();
        }
        catch(Exception e){info.Text=e.Message;}
    }
    public override void _UnhandledInput(InputEvent e)
    {
        if(map==null) return;
        if(e is InputEventMouseMotion m && m.ButtonMask.HasFlag(MouseButtonMask.Right)) pan+=m.Relative;
        else if(e is InputEventMouseButton b && b.Pressed)
        {
            if(b.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                var old=zoom;
                zoom=Math.Clamp(zoom*(b.ButtonIndex==MouseButton.WheelUp?1.2f:1/1.2f),.5f,40);
                var d=b.Position-Center;
                pan=d-(d-pan)*zoom/old;
            }
            if(b.ButtonIndex==MouseButton.Left)
            {
                var s=map.Systems.MinBy(t=>Pos(t).DistanceSquaredTo(b.Position))!;
                if(Pos(s).DistanceTo(b.Position)>14) return;
                selected=s.Id;
                info.Text=$"VW-{s.Id:D5}    /    Class {s.Stars[0].Type}\nPlanets   {s.Planets}\nOre index   {s.Ore}/100\nRoutes   {map.Lanes.Count(l=>l.A==s.Id || l.B==s.Id)}\nX {s.X:F1}    Y {s.Y:F1}";
            }
        }
        else return;
        QueueRedraw();
    }
    public override void _Draw()
    {
        if(map==null) return;
        if(lanes) foreach(var e in map.Lanes)
        {
            bool active=e.A==selected || e.B==selected;
            DrawLine(Pos(map.Systems[e.A]),Pos(map.Systems[e.B]),active?mint:new Color("294160"),active?2:1,true);
        }
        foreach(var s in map.Systems)
        {
            Vector2 p=Pos(s);
            if(!GetViewportRect().HasPoint(p)) continue;
            Color c=s.Stars[0].Type switch{"M"=>new("ff997a"),"K"=>new("ffcb85"),"A"=>new("95ceff"),_=>pale};
            float r=Math.Clamp(45f/MathF.Sqrt(map.Systems.Length)*MathF.Sqrt(zoom),1.3f,5f);
            DrawCircle(p,r*2.3f,new Color(c,.13f));
            DrawCircle(p,r,c);
            if(s.Id==selected) DrawArc(p,11,0,Mathf.Tau,36,mint,2,true);
        }
        DrawString(ThemeDB.FallbackFont,new(296,34),$"SEED {map.Settings.Seed}     /     {map.Systems.Length:N0} SYSTEMS     /     {map.Lanes.Length:N0} LANES",fontSize:15,modulate:mint);
        DrawString(ThemeDB.FallbackFont,new(296,Size.Y-22),"Wheel to zoom     ·     Right-drag to pan     ·     Click a star to inspect",fontSize:15,modulate:dim);
    }
}
