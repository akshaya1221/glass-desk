using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;

[DataContract] public class TaskEntry {
    [DataMember] public string Text, Day;
    [DataMember] public bool Done;
}
[DataContract] public class TileLayout {
    [DataMember] public double X,Y,W,H;
    [DataMember] public int? Opacity;
}
[DataContract] public class State {
    [DataMember] public bool? Weather, Photo;
    [DataMember] public string PhotoPath, City;
    [DataMember] public bool FitPhoto;
    [DataMember] public double Latitude, Longitude;
    [DataMember] public Dictionary<string,TileLayout> Layouts=new Dictionary<string,TileLayout>();
    [DataMember] public Dictionary<string,int> GlassChecks=new Dictionary<string,int>();
    [DataMember] public int Theme=0, Goal=8, Glass=68, Size=600, Minutes=25;
    [DataMember] public bool Clock=true, Calendar=true, Tasks=true, Timer=true, Water=true, Note=false, Countdown=false, Military=false, OnTop=false;
    [DataMember] public string Notes="", CountdownTitle="", CountdownDay="";
    [DataMember] public double? Left, Top;
    [DataMember] public List<TaskEntry> List=new List<TaskEntry>();
    [DataMember] public Dictionary<string,int> Drinks=new Dictionary<string,int>();
    public static State Read(string file) {
        if(!File.Exists(file))return new State();
        const long maxSettingsBytes=1024*1024;
        if(new FileInfo(file).Length>maxSettingsBytes)throw new InvalidDataException("Settings file is too large.");
        using(var stream=File.OpenRead(file))return (State)new DataContractJsonSerializer(typeof(State)).ReadObject(stream);
    }
    public void Write(string file) {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        using(var stream=File.Create(file+".tmp"))new DataContractJsonSerializer(typeof(State)).WriteObject(stream,this);
        if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);
    }
}
class Desk : Window {
    static readonly string[] ThemeNames={"Lilac dusk","Rose quartz","Ocean mist","Matcha","Vanilla"};
    static readonly string[,] Palette={
       {"#21182E","#332443","#FCF5FF","#D9BCEF","#EAD9FF"},
       {"#301C2B","#4C2940","#FFF5FA","#F9B6D3","#FFE1EF"},
       {"#112735","#1F394B","#F0FAFF","#9FE0F9","#CDEFFA"},
       {"#182922","#283F34","#F1FCF3","#B9E2BD","#D8F3D8"},
       {"#FFF3E1","#FFFAF1","#30241E","#734C3A","#5B4438"}
    };
    bool testing;
    readonly string file;
    static readonly HttpClient network=new HttpClient {Timeout=TimeSpan.FromSeconds(9)};
    DateTime weatherDue=DateTime.MinValue;
    bool fetching;
    WeatherResult weather;
    TextBlock cityText, degreesText, summaryText, sourceText, sky;
    Border photoFrame;
    readonly Dictionary<string,ScaleTransform> scales=new Dictionary<string,ScaleTransform>();
    readonly State s;
    readonly DispatcherTimer beat=new DispatcherTimer(), debounce=new DispatcherTimer();
    DateTime day=DateTime.Today, month=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1), waterDate=DateTime.Today;
    DateTime? deadline;
    int remaining;
    bool ready, finished;
    readonly Dictionary<string,Window> tiles=new Dictionary<string,Window>();
    readonly Dictionary<string,Border> tileSurfaces=new Dictionary<string,Border>();
    bool rebuilding, quitting;
    Window owner;
    ProgressBar waterRail;
    UniformGrid waterIcons;
    readonly List<ToggleButton> drinking=new List<ToggleButton>();
    TextBlock time, date, timerText, waterText, banner;
    Button start;
    UniformGrid monthGrid;
    StackPanel tasks;
    ComboBox taskView;
    TextBox taskInput;
    static Brush B(string color,int alpha=255) {
        Color c=(Color)ColorConverter.ConvertFromString(color);return new SolidColorBrush(Color.FromArgb((byte)alpha,c.R,c.G,c.B));
    }
    string P(int col) {return Palette[Math.Max(0,Math.Min(ThemeNames.Length-1,s.Theme)),col];}
    static int Bound(int n,int lo,int hi){return Math.Max(lo,Math.Min(hi,n));}
    static string Key(DateTime d){return d.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    static Thickness Gap(double t=0,double b=0){return new Thickness(0,t,0,b);}
    TextBlock Label(string value,int size=13,bool strong=false) {
        return new TextBlock {Text=value,FontSize=size,TextWrapping=TextWrapping.Wrap,Foreground=B(P(2)),
            FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal};
    }
    Button Action(string caption, RoutedEventHandler fn=null,bool active=false) {
        var b=new Button {Content=caption,Cursor=Cursors.Hand,Padding=new Thickness(9,5,9,5),MinHeight=29,
           Background=active?B(P(3)):B(P(1)),Foreground=active?B(P(0)):B(P(2)),BorderThickness=new Thickness(0),
           Margin=new Thickness(2),ToolTip=caption};
        var template=new ControlTemplate(typeof(Button));
        var area=new FrameworkElementFactory(typeof(Border));
        area.SetValue(Border.CornerRadiusProperty,new CornerRadius(8));
        area.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);
        presenter.SetBinding(ContentPresenter.MarginProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
        area.AppendChild(presenter);template.VisualTree=area;
        var hover=new Trigger {Property=UIElement.IsMouseOverProperty,Value=true};
        hover.Setters.Add(new Setter(UIElement.OpacityProperty,0.82));template.Triggers.Add(hover);b.Template=template;
        if(fn!=null)b.Click+=fn;return b;
    }
    TextBox Entry(string value="") {
        return new TextBox {Text=value,Padding=new Thickness(7,4,7,4),MinHeight=28,FontSize=13,Foreground=B(P(2)),CaretBrush=B(P(2)),
            Background=B(P(1),190),BorderBrush=B(P(3),75)};
    }
    StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal};}
    StackPanel Card(string heading) {
        var x=new StackPanel();
        var border=new Border{Padding=new Thickness(12),Margin=new Thickness(0,0,0,10),CornerRadius=new CornerRadius(15),Child=x,
            Background=B(P(1),s.Glass*255/100),BorderBrush=B(P(3),68),BorderThickness=new Thickness(1)};
        x.Tag=border;var title=Label(heading,12,true);title.Foreground=B(P(3));title.Margin=Gap(0,7);x.Children.Add(title);return x;
    }
    void Persist() {
        try{s.Write(file);if(banner!=null)banner.Text="";}
        catch(Exception){if(banner!=null)banner.Text="Could not save changes. Check folder access.";}
    }
    void Later(){debounce.Stop();debounce.Start();}
    Desk(string path,bool test) {
        testing=test;file=path;string warning="";
        try{s=State.Read(file);}catch{s=new State();warning="Saved settings could not be loaded.";}
        s.Goal=Bound(s.Goal,1,16);s.Minutes=Bound(s.Minutes,1,180);s.Glass=Bound(s.Glass,0,100);
        if(s.Layouts==null)s.Layouts=new Dictionary<string,TileLayout>();
        if(s.GlassChecks==null)s.GlassChecks=new Dictionary<string,int>();
        if(s.Drinks==null)s.Drinks=new Dictionary<string,int>();
        if(s.List==null)s.List=new List<TaskEntry>();
        if(!s.Weather.HasValue)s.Weather=true;if(!s.Photo.HasValue)s.Photo=true;
        if(String.IsNullOrWhiteSpace(s.City)){s.City="Hyderabad";s.Latitude=17.385;s.Longitude=78.4867;}
        remaining=s.Minutes*60;
        debounce.Interval=TimeSpan.FromMilliseconds(380);debounce.Tick+=(o,e)=>{debounce.Stop();Persist();};
        beat.Interval=TimeSpan.FromMilliseconds(250);beat.Tick+=(o,e)=>Tick();
        Application.Current.Exit+=(o,e)=>{debounce.Stop();beat.Stop();Persist();};
        Build();
        if(warning!=""&&banner!=null)banner.Text=warning;
        beat.Start();ready=true;
    }
    TileLayout DefaultBox(string key) {
        var a=SystemParameters.WorkArea;
        double w=Math.Min(292,Math.Max(234,(a.Width-48)/3)), gap=12;
        var left=Math.Max(a.Left+10,a.Right-(w*3+gap*2)-20);
        int col=key=="clock"||key=="timer"||key=="weather"?0:key=="calendar"||key=="water"||key=="note"?1:2;
        double y=key=="timer"?165:key=="water"?352:key=="photo"?321:key=="weather"?362:key=="note"?570:key=="countdown"?567:20;
        double h=key=="clock"?133:key=="calendar"?316:key=="tasks"?284:key=="timer"?180:key=="water"?205:key=="note"?164:key=="weather"?192:key=="photo"?228:126;
        return new TileLayout{X=left+col*(w+gap),Y=a.Top+y,W=w,H=h};
    }
    void HideCard(string key) {
        switch(key){case "clock":s.Clock=false;break;case "calendar":s.Calendar=false;break;
        case "tasks":s.Tasks=false;break;case "timer":s.Timer=false;break;case "water":s.Water=false;break;
        case "note":s.Note=false;break;case "countdown":s.Countdown=false;break;case "weather":s.Weather=false;break;case "photo":s.Photo=false;break;}
        Persist();
    }
    void SettingsFor(Window window) {
        owner=window;Settings().ShowDialog();owner=null;
    }
    void ArrangeDefaults() {
        foreach(var item in tiles) {
            var tile=item.Value;var a=SystemParameters.WorkArea;var box=DefaultBox(item.Key);
            var saved=s.Layouts[item.Key]; tile.Width=box.W;tile.Height=box.H;
            tile.Left=Math.Max(a.Left,Math.Min(box.X,a.Right-tile.Width));
            tile.Top=Math.Max(a.Top,Math.Min(box.Y,a.Bottom-tile.Height));
            saved.X=tile.Left;saved.Y=tile.Top;saved.W=tile.Width;saved.H=tile.Height;
        }
        Persist();
    }
    void Tile(string key,string caption,string hint,StackPanel contents,bool photoOnly=false) {
        TileLayout box;if(!s.Layouts.TryGetValue(key,out box)||box==null){box=DefaultBox(key);s.Layouts[key]=box;}
        var a=SystemParameters.WorkArea;
        int minH=key=="calendar"?230:key=="water"?151:105;
        var w=new Window {Title="Glass Desk · "+caption,WindowStyle=WindowStyle.None,
            AllowsTransparency=true,Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI"),ShowActivated=false,Topmost=s.OnTop,MinWidth=232,MinHeight=minH,
            WindowStartupLocation=WindowStartupLocation.Manual};
        w.Width=Math.Max(w.MinWidth,Math.Min(box.W,a.Width));w.Height=Math.Max(minH,Math.Min(box.H,a.Height));
        w.Left=Math.Max(a.Left,Math.Min(box.X,a.Right-w.Width));w.Top=Math.Max(a.Top,Math.Min(box.Y,a.Bottom-w.Height));
        var pane=new Border {CornerRadius=new CornerRadius(24),Padding=new Thickness(16,12,16,9),BorderThickness=new Thickness(1),
            BorderBrush=B(P(3),82)};
        var frame=new DockPanel();pane.Child=frame;w.Content=pane;
        var header=new DockPanel{LastChildFill=true,Margin=Gap(0,7)};
        DockPanel.SetDock(header,Dock.Top);frame.Children.Add(header);
        var menuButton=Action("⋯",null);menuButton.Padding=new Thickness(7,1,7,2);menuButton.MinHeight=23;
        menuButton.ToolTip="Widget settings, size and visibility";DockPanel.SetDock(menuButton,Dock.Right);header.Children.Add(menuButton);
        var title=Label(caption,14,true);title.Foreground=B(P(2));title.VerticalAlignment=VerticalAlignment.Center;
        title.Cursor=Cursors.SizeAll;title.ToolTip="Drag "+caption+" to move";header.Children.Add(title);
        title.MouseLeftButtonDown+=(o,e)=>{try{w.DragMove();}catch(InvalidOperationException){}};
        var accent=new Border {Width=23,Height=2,HorizontalAlignment=HorizontalAlignment.Left,Margin=Gap(0,7),
            CornerRadius=new CornerRadius(1),Background=B(P(3),170)};DockPanel.SetDock(accent,Dock.Top);frame.Children.Add(accent);
        var grip=new Thumb {Width=20,Height=16,HorizontalAlignment=HorizontalAlignment.Right,Cursor=Cursors.SizeNWSE,
            ToolTip="Drag to resize only "+caption};
        AutomationProperties.SetName(grip,"Resize "+caption);
        var rt=new ControlTemplate(typeof(Thumb));
        var rg=new FrameworkElementFactory(typeof(Border));rg.SetValue(Border.BackgroundProperty,B(P(1),90));
        rg.SetValue(Border.CornerRadiusProperty,new CornerRadius(4));
        var rtText=new FrameworkElementFactory(typeof(TextBlock));rtText.SetValue(TextBlock.TextProperty,"⠿");
        rtText.SetValue(TextBlock.FontSizeProperty,11.0);rtText.SetValue(TextBlock.ForegroundProperty,B(P(3)));
        rtText.SetValue(TextBlock.HorizontalAlignmentProperty,HorizontalAlignment.Center);
        rtText.SetValue(TextBlock.VerticalAlignmentProperty,VerticalAlignment.Center);
        rg.AppendChild(rtText);rt.VisualTree=rg;grip.Template=rt;
        DockPanel.SetDock(grip,Dock.Bottom);frame.Children.Add(grip);
        var responsive=new ScaleTransform(1,1);scales[key]=responsive;
        if(key=="photo"){contents.LayoutTransform=responsive;frame.Children.Add(contents);}
        else{
            contents.LayoutTransform=responsive;
            frame.Children.Add(new ScrollViewer{Content=contents,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        }
        Action adapt=()=>{
            var baseline=DefaultBox(key);
            var f=Math.Max(0.72,Math.Min(2.1,Math.Pow(w.Width/baseline.W,0.66)*Math.Pow(w.Height/baseline.H,0.34)));
            responsive.ScaleX=f;responsive.ScaleY=f;title.FontSize=14*Math.Min(f,1.65);
            if(key=="photo"&&!photoOnly&&photoFrame!=null)photoFrame.Height=Math.Max(36,(w.Height-104)/f);
        };
        adapt();w.SizeChanged+=(o,e)=>adapt();
        grip.DragDelta+=(o,e)=>{
            var screen=SystemParameters.WorkArea;
            w.Width=Math.Max(w.MinWidth,Math.Min(screen.Right-w.Left,w.Width+e.HorizontalChange));
            w.Height=Math.Max(w.MinHeight,Math.Min(screen.Bottom-w.Top,w.Height+e.VerticalChange));
        };
        Action remember=()=>{if(!ready||rebuilding||quitting)return;box.X=w.Left;box.Y=w.Top;box.W=w.Width;box.H=w.Height;Later();};
        w.LocationChanged+=(o,e)=>remember();w.SizeChanged+=(o,e)=>remember();
        var menu=new ContextMenu();
        Action<string,Action> option=(name,run)=>{var item=new MenuItem{Header=name};item.Click+=(o,e)=>run();menu.Items.Add(item);};
        option("Customize widgets…",()=>SettingsFor(w));
        if(key=="weather"){option("Refresh weather",()=>RefreshWeather(true));option("Change city…",()=>PickCity(w));}
        if(key=="photo"){option("Choose photo…",()=>PickPhoto(w));option(s.FitPhoto?"Fill the frame":"Fit entire photo",()=>{s.FitPhoto=!s.FitPhoto;Persist();Build();});}
        var resize=new MenuItem{Header="Size"};
        foreach(var preset in new[]{0.82,1.0,1.22}){double scale=preset;var mi=new MenuItem {Header=scale<1?"Compact":scale>1?"Large":"Default"};
            mi.Click+=(o,e)=>{var d=DefaultBox(key);var area=SystemParameters.WorkArea;
                w.Width=Math.Max(w.MinWidth,Math.Min(area.Right-w.Left,d.W*scale));
                w.Height=Math.Max(w.MinHeight,Math.Min(area.Bottom-w.Top,d.H*scale));};
            resize.Items.Add(mi);}
        menu.Items.Add(resize);
        var shade=new MenuItem{Header="Background"};
        foreach(var pair in new[]{-1,0,35,65,90,100}){int value=pair;var mi=new MenuItem{Header=value<0?"Use app default":value==0?"Clear":value+"% opacity"};
            mi.Click+=(o,e)=>{box.Opacity=value<0?(int?)null:value;Paint(pane,box);Persist();};shade.Items.Add(mi);}
        if(!photoOnly)menu.Items.Add(shade);
        option("Reset widget positions and sizes",ArrangeDefaults);
        option("Hide this widget",()=>{if(tiles.Count<=1){SettingsFor(w);return;}HideCard(key);w.Close();});
        option("Close Glass Desk",()=>{quitting=true;Application.Current.Shutdown();});
        menuButton.ContextMenu=menu;menuButton.Click+=(o,e)=>{menu.PlacementTarget=menuButton;menu.IsOpen=true;};
        title.ContextMenu=menu;
        w.Closed+=(o,e)=>{Window current;if(!rebuilding&&tiles.TryGetValue(key,out current)&&Object.ReferenceEquals(w,current)){tiles.Remove(key);tileSurfaces.Remove(key);if(quitting)return;
            if(tiles.Count==0){quitting=true;Application.Current.Shutdown();}}};
        tiles[key]=w;tileSurfaces[key]=pane;
        if(photoOnly){
            var bare=new Grid{Background=Brushes.Transparent};
            photoFrame.Height=Double.NaN;photoFrame.CornerRadius=new CornerRadius(13);
            contents.Children.Remove(photoFrame);bare.Children.Add(photoFrame);
            photoFrame.Cursor=Cursors.SizeAll;
            photoFrame.MouseLeftButtonDown+=(o,e)=>{try{w.DragMove();}catch(InvalidOperationException){}};
            frame.Children.Remove(grip);
            grip.Width=21;grip.Height=21;grip.VerticalAlignment=VerticalAlignment.Bottom;
            var invisible=new ControlTemplate(typeof(Thumb));
            var clear=new FrameworkElementFactory(typeof(Border));clear.SetValue(Border.BackgroundProperty,Brushes.Transparent);
            invisible.VisualTree=clear;grip.Template=invisible;
            bare.Children.Add(grip);bare.ContextMenu=menu;
            w.Content=bare;
        }else Paint(pane,box);
        w.Show();
    }
    void Paint(Border pane,TileLayout box){
        int alpha=Bound(box.Opacity??s.Glass,0,100)*255/100;
        Color c=(Color)ColorConverter.ConvertFromString(P(0)),t=(Color)ColorConverter.ConvertFromString(P(1));
        pane.Background=new LinearGradientBrush(Color.FromArgb((byte)alpha,t.R,t.G,t.B),
            Color.FromArgb((byte)alpha,c.R,c.G,c.B),66);
    }
    void Build() {
        rebuilding=true;
        var prior=tiles.Values.ToArray();
        tiles.Clear();tileSurfaces.Clear();
        banner=null;time=null;date=null;timerText=null;waterText=null;waterIcons=null;waterRail=null;
        monthGrid=null;tasks=null;taskView=null;drinking.Clear();cityText=null;photoFrame=null;
        if(s.Clock) {
            var p=new StackPanel();time=Label("",37,true);date=Label("",12);date.Foreground=B(P(4));
            time.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");
            p.Children.Add(time);p.Children.Add(date);Tile("clock","Clock","Live local time",p);
        }
        if(s.Calendar) {
            var cp=new StackPanel();var nav=new DockPanel();
            var prev=Action("‹",(o,e)=>{month=month.AddMonths(-1);RenderMonth();});prev.ToolTip="Previous month";
            var next=Action("›",(o,e)=>{month=month.AddMonths(1);RenderMonth();});next.ToolTip="Next month";
            DockPanel.SetDock(prev,Dock.Left);DockPanel.SetDock(next,Dock.Right);nav.Children.Add(prev);nav.Children.Add(next);
            var monthLabel=Label("",15,true);monthLabel.VerticalAlignment=VerticalAlignment.Center;monthLabel.TextAlignment=TextAlignment.Center;nav.Children.Add(monthLabel);
            cp.Children.Add(nav);monthGrid=new UniformGrid{Columns=7,Tag=monthLabel,Margin=Gap(4,4)};cp.Children.Add(monthGrid);
            cp.Children.Add(Action("Today",(o,e)=>SelectDay(DateTime.Today)));
            Tile("calendar","Calendar","Pick a day to view its tasks",cp);RenderMonth();
        }
        if(s.Tasks) {
            var tp=new StackPanel();
            taskView=new ComboBox{ItemsSource=new[]{"Selected date","All tasks"},SelectedIndex=0,Margin=Gap(0,6)};
            taskView.SelectionChanged+=(o,e)=>RenderTasks();tp.Children.Add(taskView);
            var addLine=new DockPanel();var plus=Action("Add",(o,e)=>AddTask(),true);DockPanel.SetDock(plus,Dock.Right);addLine.Children.Add(plus);
            taskInput=Entry();taskInput.MaxLength=180;taskInput.ToolTip="New task for the selected calendar day";
            taskInput.KeyDown+=(o,e)=>{if(e.Key==System.Windows.Input.Key.Enter){AddTask();e.Handled=true;}};
            addLine.Children.Add(taskInput);tp.Children.Add(addLine);
            tasks=new StackPanel();tp.Children.Add(tasks);banner=Label("",11);tp.Children.Add(banner);
            Tile("tasks","To-do list","Saved on this computer",tp);RenderTasks();
        }
        if(s.Timer) {
            var t=new StackPanel();timerText=Label("",33,true);t.Children.Add(timerText);var buttons=Row();
            start=Action("Start",(o,e)=>ToggleTimer(),true);buttons.Children.Add(start);
            buttons.Children.Add(Action("Reset",(o,e)=>ResetTimer()));t.Children.Add(buttons);
            var presets=Row();foreach(int m in new[]{5,25,50}) {int p=m;presets.Children.Add(Action(p+"m",(o,e)=>{s.Minutes=p;ResetTimer();Persist();}));}
            t.Children.Add(presets);Tile("timer","Focus timer","Start, pause or reset",t);
        }
        if(s.Water) {
            var h=new StackPanel();waterText=Label("",14,true);h.Children.Add(waterText);
            waterRail=new ProgressBar{Height=4,Maximum=s.Goal,Foreground=B(P(3)),Background=B(P(1),170),BorderThickness=new Thickness(0),Margin=Gap(5,5)};
            h.Children.Add(waterRail);waterIcons=new UniformGrid{Columns=4};h.Children.Add(waterIcons);
            Tile("water","Water tracker","Click each glass to mark it",h);RenderWater();
        }
        if(s.Note) {
            var n=new StackPanel();var input=Entry(s.Notes??"");input.AcceptsReturn=true;input.TextWrapping=TextWrapping.Wrap;
            input.MinHeight=60;input.TextChanged+=(o,e)=>{s.Notes=input.Text;Later();};n.Children.Add(input);
            Tile("note","Sticky note","Saves as you type",n);
        }
        if(s.Countdown) {
            var p=new StackPanel();DateTime target;
            if(DateTime.TryParseExact(s.CountdownDay,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out target)){
                int left=(target.Date-DateTime.Today).Days;
                p.Children.Add(Label(left==0?"Today":left>0?left+" days to go":(-left)+" days ago",25,true));
                p.Children.Add(Label(String.IsNullOrWhiteSpace(s.CountdownTitle)?target.ToString("d MMM yyyy"):s.CountdownTitle,12));
            }else p.Children.Add(Label("Choose your target date in Customize."));
            Tile("countdown","Countdown","Days until your target",p);
        }
        if(s.Weather==true)AddWeather();
        if(s.Photo==true)AddPhoto();
        foreach(var w in prior){if(w==owner)Dispatcher.BeginInvoke(new Action(()=>w.Close()));else w.Close();}
        rebuilding=false;Tick();
    }
    [DataContract] public class WeatherResult {
        [DataMember(Name="current")] public Conditions Current;
        [DataMember(Name="daily")] public DayRange Daily;
    }
    [DataContract] public class Conditions {
        [DataMember(Name="temperature_2m")] public double? Temperature;
        [DataMember(Name="apparent_temperature")] public double? Feels;
        [DataMember(Name="weather_code")] public int Code;
        [DataMember(Name="is_day")] public int IsDay;
    }
    [DataContract] public class DayRange {
        [DataMember(Name="temperature_2m_max")] public double?[] High;
        [DataMember(Name="temperature_2m_min")] public double?[] Low;
    }
    [DataContract] public class Places {
        [DataMember(Name="results")] public Place[] Results;
    }
    [DataContract] public class Place {
        [DataMember(Name="name")] public string Name;
        [DataMember(Name="admin1")] public string Region;
        [DataMember(Name="country")] public string Country;
        [DataMember(Name="latitude")] public double Lat;
        [DataMember(Name="longitude")] public double Lon;
        public string Display {get{return String.Join(", ",new[]{Name,Region,Country}.Where(t=>!String.IsNullOrWhiteSpace(t)).Distinct());}}
    }
    static T Json<T>(string value){using(var b=new MemoryStream(Encoding.UTF8.GetBytes(value)))return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(b);}
    void AddWeather(){
        var p=new StackPanel();var header=new DockPanel();
        var change=Action("Change city",(o,e)=>PickCity(tiles["weather"]));change.FontSize=11;
        DockPanel.SetDock(change,Dock.Right);header.Children.Add(change);
        cityText=Label(s.City,14,true);cityText.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(cityText);p.Children.Add(header);
        var row=new DockPanel();sky=Label("☁",32,true);sky.Foreground=B(P(3));DockPanel.SetDock(sky,Dock.Right);row.Children.Add(sky);
        degreesText=Label("—",34,true);row.Children.Add(degreesText);p.Children.Add(row);
        summaryText=Label("",12,true);p.Children.Add(summaryText);sourceText=Label("",10);sourceText.Foreground=B(P(4));sourceText.Margin=Gap(5);p.Children.Add(sourceText);
        Tile("weather","Weather","Current conditions, today’s high and low",p);ShowWeather(null);
    }
    static string WeatherLabel(int n){
        if(n==0)return "Clear";if(n==1)return "Mostly clear";if(n==2)return "Partly cloudy";if(n==3)return "Cloudy";
        if(n==45||n==48)return "Fog";if(n>=51&&n<=57)return "Drizzle";if(n==66||n==67)return "Freezing rain";
        if(n>=61&&n<=67)return "Rain";if(n>=71&&n<=77||n==85||n==86)return "Snow";
        if(n>=80&&n<=82)return "Rain showers";if(n>=95)return "Thunderstorms";return "Conditions unavailable";
    }
    static string Degree(double? n){return n.HasValue?Math.Round(n.Value).ToString(CultureInfo.InvariantCulture)+"°":"—";}
    void ShowWeather(string failure){
        if(cityText==null)return;
        cityText.Text=s.City;
        var c=weather==null?null:weather.Current;var d=weather==null?null:weather.Daily;
        degreesText.Text=c==null?"—":Degree(c.Temperature);
        sky.Text=c==null?"☁":c.Code==0?(c.IsDay==1?"☀":"☾"):c.Code>=95?"ϟ":c.Code>=51&&c.Code<=82?"☂":"☁";
        summaryText.Text=c==null?(failure??"Getting your forecast…"):WeatherLabel(c.Code);
        sourceText.Text=c==null?"Open-Meteo • °C":"H "+Degree(d!=null&&d.High!=null?d.High.FirstOrDefault():null)+"  L "+Degree(d!=null&&d.Low!=null?d.Low.FirstOrDefault():null)+"  ·  Feels "+Degree(c.Feels)+"\n"+(failure==null?"Open-Meteo • °C":"Previous reading • offline");
    }
    static string ForecastUrl(double lat,double lon){
        return "https://api.open-meteo.com/v1/forecast?latitude="+lat.ToString("0.#####",CultureInfo.InvariantCulture)+"&longitude="+lon.ToString("0.#####",CultureInfo.InvariantCulture)+"&current=temperature_2m,apparent_temperature,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min&forecast_days=1&timezone=auto";
    }
    async void RefreshWeather(bool manual){
        if(testing||fetching||cityText==null)return;
        if(manual)sourceText.Text="Updating…";
        fetching=true;
        string stamp=s.City+"|"+s.Latitude+"|"+s.Longitude;
        string url=ForecastUrl(s.Latitude,s.Longitude);
        WeatherResult value=null;
        try{
            value=Json<WeatherResult>(await network.GetStringAsync(url).ConfigureAwait(false));
            if(value.Current==null||!value.Current.Temperature.HasValue)value=null;
        }catch{value=null;}
        if(Dispatcher.HasShutdownStarted)return;
        _=Dispatcher.BeginInvoke(new Action(()=>{
            fetching=false;
            if(stamp!=s.City+"|"+s.Latitude+"|"+s.Longitude)return;
            if(value!=null){weather=value;weatherDue=DateTime.UtcNow.AddMinutes(25);ShowWeather(null);}
            else{weatherDue=DateTime.UtcNow.AddMinutes(5);ShowWeather("Weather offline. Try Refresh.");}
        }),DispatcherPriority.Normal);
    }
    void PickCity(Window ownerWindow){
        var d=new Window{Title="Weather city",Owner=ownerWindow,ShowInTaskbar=false,Width=342,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,Background=B(P(0))};
        var p=new StackPanel{Margin=new Thickness(16)};d.Content=p;
        p.Children.Add(Label("Find your city",22,true));var hint=Label("Type a city name.",12);hint.Margin=Gap(4,7);p.Children.Add(hint);
        var input=Entry(s.City);input.MaxLength=80;p.Children.Add(input);
        var list=new ListBox{DisplayMemberPath="Display",MaxHeight=130,Background=B(P(1)),Foreground=B(P(2)),Margin=Gap(7,7)};p.Children.Add(list);
        var row=Row();p.Children.Add(row);
        var search=Action("Search",null,true);search.IsDefault=true;row.Children.Add(search);
        var use=Action("Use city");use.IsEnabled=false;row.Children.Add(use);
        var cancel=Action("Cancel");cancel.IsCancel=true;row.Children.Add(cancel);
        bool open=true;d.Closed+=(o,e)=>open=false;
        Action choose=()=>{
            var place=list.SelectedItem as Place;if(place==null)return;
            s.City=place.Name;s.Latitude=place.Lat;s.Longitude=place.Lon;
            weather=null;weatherDue=DateTime.MinValue;Persist();ShowWeather(null);d.DialogResult=true;
        };
        use.Click+=(o,e)=>choose();list.MouseDoubleClick+=(o,e)=>choose();list.SelectionChanged+=(o,e)=>use.IsEnabled=list.SelectedItem!=null;
        search.Click+=async(o,e)=>{
            var term=input.Text.Trim();if(term.Length<2){hint.Text="Enter at least two letters.";return;}
            search.IsEnabled=false;list.ItemsSource=null;hint.Text="Searching…";
            try{
                var places=Json<Places>(await network.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?name="+Uri.EscapeDataString(term)+"&count=6&language=en"));
                if(!open)return;
                list.ItemsSource=places.Results;
                hint.Text=places.Results==null||places.Results.Length==0?"No matching cities. Try another spelling.":"Choose a match, then select Use city.";
                if(places.Results!=null&&places.Results.Length>0)list.SelectedIndex=0;
            }catch{if(open)hint.Text="Search unavailable. Try again when online.";}
            finally{if(open)search.IsEnabled=true;}
        };
        d.Loaded+=(o,e)=>{input.Focus();input.SelectAll();};d.ShowDialog();
    }
    static BitmapSource ReadPhoto(string file){
        if(String.IsNullOrWhiteSpace(file)||!File.Exists(file))return null;
        using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
            var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=1440;
            img.StreamSource=input;img.EndInit();img.Freeze();return img;
        }
    }
    void AddPhoto(){
        var p=new StackPanel();photoFrame=new Border{Height=118,CornerRadius=new CornerRadius(14),
            Background=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(P(1)),(Color)ColorConverter.ConvertFromString(P(3)),145)};
        p.Children.Add(photoFrame);
        BitmapSource img=null;try{img=ReadPhoto(s.PhotoPath);}catch{}
        if(img!=null){
            photoFrame.Background=new ImageBrush(img){Stretch=s.FitPhoto?Stretch.Uniform:Stretch.UniformToFill};
            Tile("photo","Photo frame","A photo from your computer",p,true);return;
        }
        else{
            var glyph=Label("▧",38,true);glyph.HorizontalAlignment=HorizontalAlignment.Center;glyph.VerticalAlignment=VerticalAlignment.Center;photoFrame.Child=glyph;
        }
        var change=Action(img==null?"Choose a photo":"Change photo",(o,e)=>PickPhoto(tiles["photo"]),img==null);change.Margin=Gap(6);p.Children.Add(change);
        Tile("photo","Photo frame","A photo from your computer",p);
    }
    void PickPhoto(Window ownerWindow){
        var dialog=new Microsoft.Win32.OpenFileDialog{Title="Choose a photo",CheckFileExists=true,
            Filter="Photos (*.jpg;*.jpeg;*.png;*.bmp;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif"};
        if(dialog.ShowDialog(ownerWindow)!=true)return;
        try{if(ReadPhoto(dialog.FileName)==null)throw new IOException();}
        catch{MessageBox.Show(ownerWindow,"Could not open that photo. Try a JPG or PNG.","Photo frame");return;}
        s.PhotoPath=dialog.FileName;Persist();Build();
    }
    void SelectDay(DateTime d){day=d.Date;month=new DateTime(d.Year,d.Month,1);RenderMonth();RenderTasks();}
    void RenderMonth() {
        if(monthGrid==null)return;((TextBlock)monthGrid.Tag).Text=month.ToString("MMMM yyyy");
        monthGrid.Children.Clear();
        foreach(string name in new[]{"M","T","W","T","F","S","S"}) {
           var l=Label(name,11,true);l.TextAlignment=TextAlignment.Center;l.Foreground=B(P(4));l.Margin=Gap(5,3);monthGrid.Children.Add(l);
        }
        int off=((int)month.DayOfWeek+6)%7;
        for(int i=0;i<42;i++) {
            DateTime d=month.AddDays(i-off);
            if(d.Month!=month.Month){monthGrid.Children.Add(new TextBlock());continue;}
            string caption=d.Day.ToString();
            if(s.List.Any(x=>x.Day==Key(d)))caption+="�";
            var item=Action(caption,(o,e)=>SelectDay(d),d==day);
            item.Padding=new Thickness(1,3,1,3);item.MinHeight=25;item.FontSize=11;item.ToolTip=d.ToString("dddd, d MMMM yyyy");
            if(d==DateTime.Today && d!=day)item.Foreground=B(P(3));
            monthGrid.Children.Add(item);
        }
    }
    void AddTask(){
        string value=taskInput.Text.Trim();if(value=="")return;
        s.List.Add(new TaskEntry{Text=value,Day=Key(day)});taskInput.Clear();Persist();RenderTasks();RenderMonth();
    }
    void RenderTasks() {
        if(tasks==null || taskView==null)return;tasks.Children.Clear();
        bool all=taskView.SelectedIndex==1;
        var filtered=s.List.Where(x=>all || x.Day==Key(day)).OrderBy(x=>x.Done).ThenBy(x=>x.Day).ToList();
        var label=Label(all?"Showing all dates":day.ToString("ddd, d MMM"),12,true);label.Margin=Gap(5,4);tasks.Children.Add(label);
        if(filtered.Count==0){tasks.Children.Add(Label("Nothing here yet. Add a task above.",12));return;}
        foreach(var entry in filtered){
            var row=new DockPanel{Margin=Gap(1,1)};
            var del=Action("x",(o,e)=>{s.List.Remove(entry);Persist();RenderTasks();RenderMonth();});del.MinHeight=22;del.Padding=new Thickness(6,1,6,1);
            del.ToolTip="Delete task";DockPanel.SetDock(del,Dock.Right);row.Children.Add(del);
            var content=Label(entry.Text+(all?"  ("+entry.Day+")":""),12);if(entry.Done)content.TextDecorations=TextDecorations.Strikethrough;
            var item=new CheckBox{Content=content,IsChecked=entry.Done,Foreground=B(P(2)),VerticalAlignment=VerticalAlignment.Center};
            item.Click+=(o,e)=>{entry.Done=item.IsChecked==true;Persist();RenderTasks();};row.Children.Add(item);tasks.Children.Add(row);
        }
    }
    int WaterMask(DateTime date){
        int mask;if(s.GlassChecks.TryGetValue(Key(date),out mask))return mask;
        int old;if(!s.Drinks.TryGetValue(Key(date),out old))return 0;
        return (1<<Bound(old,0,16))-1;
    }
    static int Count(int mask,int goal){int total=0;for(int i=0;i<goal;i++)if((mask&(1<<i))!=0)total++;return total;}
    void UpdateWaterUi(){
        int mask=WaterMask(DateTime.Today);
        int count=Count(mask,s.Goal);
        waterText.Text=count+" of "+s.Goal+" glasses today";waterRail.Value=count;
        for(int i=0;i<drinking.Count;i++){
            var button=drinking[i];bool full=(mask&(1<<i))!=0;
            button.IsChecked=full;button.Content=Glass(full);
            button.ToolTip="Glass "+(i+1)+(full?" • checked":" • unchecked");
        }
    }
    FrameworkElement Glass(bool full) {
        var g=new Canvas{Width=29,Height=34};
        var shell=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 4,4 L 25,4 L 22,29 Q 21.6,31 19.5,31 L 9.5,31 Q 7.5,31 7,29 Z"),
           Fill=B(P(3),full?49:14),Stroke=B(P(3),full?255:172),StrokeThickness=1.45};
        g.Children.Add(shell);
        if(full){
            g.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M 6.25,14 Q 10.3,12 14.5,14 Q 18.6,16 22.8,14 L 21.05,28.2 Q 20.8,29.4 19.6,29.4 L 9.5,29.4 Q 8.3,29.4 8.05,28.2 Z"),
                Fill=new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#9DEFFF"),(Color)ColorConverter.ConvertFromString("#429DEA"),87)});
            g.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M 11,21.8 L 13.4,24 L 18.5,19"),Stroke=Brushes.White,StrokeThickness=1.5,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round});
        }
        g.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M 7.6,7.1 L 8.6,13"),Stroke=B("#FFFFFF",150),StrokeThickness=0.8,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        return new Viewbox{Child=g,Width=26,Height=32,Stretch=Stretch.Uniform};
    }
    void RenderWater(){
        if(waterIcons==null)return;
        waterIcons.Children.Clear();drinking.Clear();
        for(int i=0;i<s.Goal;i++){
            int bit=1<<i;
            var item=new ToggleButton{Margin=new Thickness(2),MinWidth=35,Height=37,Background=B(P(3),19),
                BorderThickness=new Thickness(0),Cursor=Cursors.Hand};
            AutomationProperties.SetName(item,"Glass "+(i+1));
            var template=new ControlTemplate(typeof(ToggleButton));
            var surface=new FrameworkElementFactory(typeof(Border));surface.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
            surface.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
            var display=new FrameworkElementFactory(typeof(ContentPresenter));display.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            display.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);surface.AppendChild(display);template.VisualTree=surface;
            var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Control.BackgroundProperty,B(P(3),52)));template.Triggers.Add(hover);
            item.Template=template;
            item.Click+=(o,e)=>{int mask=WaterMask(DateTime.Today);s.GlassChecks[Key(DateTime.Today)]=mask^bit;Persist();UpdateWaterUi();};
            drinking.Add(item);waterIcons.Children.Add(item);
        }
        UpdateWaterUi();
    }
    void Tick(){
        var now=DateTime.Now;
        if(time!=null){time.Text=now.ToString(s.Military?"HH:mm":"h:mm tt");date.Text=now.ToString("dddd, d MMMM");}
        if(waterDate!=DateTime.Today){waterDate=DateTime.Today;if(s.Countdown&&!rebuilding)Build();else{RenderWater();RenderMonth();}}
        if(deadline.HasValue){remaining=Math.Max(0,(int)Math.Ceiling((deadline.Value-DateTime.UtcNow).TotalSeconds));if(remaining==0){
           deadline=null;finished=true;System.Media.SystemSounds.Asterisk.Play();
        }}
        if(!testing&&cityText!=null&&DateTime.UtcNow>=weatherDue&&!fetching)RefreshWeather(false);
        if(timerText!=null){timerText.Text=finished?"Time's up":(remaining/60).ToString("00")+":"+(remaining%60).ToString("00");
            start.Content=deadline.HasValue?"Pause":finished?"Restart":remaining<s.Minutes*60?"Resume":"Start";}
    }
    void ResetTimer(){deadline=null;remaining=s.Minutes*60;finished=false;Tick();}
    void ToggleTimer(){
        Tick();
        if(deadline.HasValue)deadline=null;
        else{if(remaining<=0)remaining=s.Minutes*60;finished=false;deadline=DateTime.UtcNow.AddSeconds(remaining);}
        Tick();
    }
    Window Settings(){
        var w=new Window {Title="Customize Glass Desk",Owner=owner,Width=370,SizeToContent=SizeToContent.Height,
             ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        var p=new StackPanel{Margin=new Thickness(17)};
        w.Content=new ScrollViewer{Content=p,MaxHeight=Math.Max(300,SystemParameters.WorkArea.Height-70),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        p.Children.Add(new TextBlock{Text="Make it yours",FontSize=22,FontWeight=FontWeights.SemiBold,Margin=Gap(0,7)});
        var theme=new ComboBox{ItemsSource=ThemeNames,SelectedIndex=s.Theme};p.Children.Add(new TextBlock{Text="Color palette"});p.Children.Add(theme);
        var glass=new Slider{Minimum=0,Maximum=100,Value=s.Glass,TickFrequency=1,IsSnapToTickEnabled=true,AutoToolTipPlacement=AutoToolTipPlacement.TopLeft};
        p.Children.Add(new TextBlock{Text="Background opacity (0 = clear)",Margin=Gap(5,0)});p.Children.Add(glass);
        p.Children.Add(new TextBlock{Text="Drag each widget’s bottom-right corner to resize it.",TextWrapping=TextWrapping.Wrap,Margin=Gap(4,5)});
        var section=new WrapPanel{Margin=Gap(4,5)};p.Children.Add(new TextBlock{Text="Cards",FontWeight=FontWeights.SemiBold});p.Children.Add(section);
        var names=new[]{"Clock","Calendar","To-do list","Timer","Water","Sticky note","Countdown","Weather","Photo frame"};
        var values=new[]{s.Clock,s.Calendar,s.Tasks,s.Timer,s.Water,s.Note,s.Countdown,s.Weather==true,s.Photo==true};
        var controls=new CheckBox[names.Length];
        for(int i=0;i<names.Length;i++){controls[i]=new CheckBox{Content=names[i],IsChecked=values[i],Margin=new Thickness(0,2,10,2)};section.Children.Add(controls[i]);}
        var h=new CheckBox{Content="Use 24-hour clock",IsChecked=s.Military,Margin=Gap(3,3)};
        var top=new CheckBox{Content="Keep panel above other apps",IsChecked=s.OnTop,Margin=Gap(3,3)};p.Children.Add(h);p.Children.Add(top);
        var goal=new TextBox{Text=s.Goal.ToString(),MaxLength=2};p.Children.Add(new TextBlock{Text="Daily glasses (1-16)",Margin=Gap(5,0)});p.Children.Add(goal);
        var mins=new TextBox{Text=s.Minutes.ToString(),MaxLength=3};p.Children.Add(new TextBlock{Text="Custom focus minutes (1-180)",Margin=Gap(5,0)});p.Children.Add(mins);
        var title=new TextBox{Text=s.CountdownTitle,MaxLength=70};p.Children.Add(new TextBlock{Text="Countdown label",Margin=Gap(5,0)});p.Children.Add(title);
        DateTime parsed;DateTime? selected=DateTime.TryParseExact(s.CountdownDay,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)?(DateTime?)parsed:null;
        var calendar=new DatePicker{SelectedDate=selected};p.Children.Add(new TextBlock{Text="Countdown target date",Margin=Gap(5,0)});p.Children.Add(calendar);
        var alert=new TextBlock{Foreground=Brushes.Firebrick,TextWrapping=TextWrapping.Wrap,Margin=Gap(5,0)};p.Children.Add(alert);
        var buttons=Row();buttons.HorizontalAlignment=HorizontalAlignment.Right;p.Children.Add(buttons);
        var cancel=new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(5),Padding=new Thickness(8,3,8,3)};
        var save=new Button{Content="Save changes",IsDefault=true,Margin=new Thickness(5),Padding=new Thickness(8,3,8,3)};
        buttons.Children.Add(cancel);buttons.Children.Add(save);w.Tag=save;
        save.Click+=(o,e)=>{
            int g,m;
            if(!Int32.TryParse(goal.Text,out g)||g<1||g>16||!Int32.TryParse(mins.Text,out m)||m<1||m>180){
                alert.Text="Enter 1-16 glasses and 1-180 minutes.";return;
            }
            var k=controls.Select(x=>x.IsChecked==true).ToArray();
            if(!k.Any(x=>x)){alert.Text="Select at least one card.";return;}
            if(k[6]&&!calendar.SelectedDate.HasValue){alert.Text="Choose a date for the countdown.";return;}
            s.Clock=k[0];s.Calendar=k[1];s.Tasks=k[2];s.Timer=k[3];s.Water=k[4];s.Note=k[5];s.Countdown=k[6];s.Weather=k[7];s.Photo=k[8];
            bool change=s.Minutes!=m;s.Goal=g;s.Minutes=m;s.Military=h.IsChecked==true;s.OnTop=top.IsChecked==true;
            s.CountdownTitle=title.Text.Trim();s.CountdownDay=calendar.SelectedDate.HasValue?Key(calendar.SelectedDate.Value):"";
            s.Theme=Math.Max(0,theme.SelectedIndex);s.Glass=(int)glass.Value;
            if(change)ResetTimer();Persist();w.DialogResult=true;
            Dispatcher.BeginInvoke(new Action(Build));
        };
        return w;
    }
    static void Need(bool condition,string label){if(!condition)throw new Exception(label);}
    [STAThread] static void Main(string[] args){
        bool test=args.Length==1&&args[0]=="--self-test";bool live=args.Length==1&&args[0]=="--live-smoke";bool first;using(var guard=new Mutex(true,(test||live)?"GlassDesk.Test.v2":"GlassDesk.Main.v1",out first)){
            if(!first)return;
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GlassDesk");
            if(test||live)dir=Path.Combine(Path.GetTempPath(),"GlassDesk.Tests");
            Directory.CreateDirectory(dir);
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var w=new Desk(Path.Combine(dir,(test||live)?"glass-live-test-"+Guid.NewGuid().ToString("N")+".json":"glass-settings.json"),test);
            if(test){
                var go=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
                go.Tick+=(o,e)=>{go.Stop();try{
                    Need(w.tiles.Count==7&&w.tiles.Values.All(tile=>tile.IsVisible&&tile.ActualWidth>=232),"Separate widgets did not render");
                    var c=w.tiles["clock"];var h=w.tiles["water"];double old=h.Width;
                    c.Left-=11;c.Width+=19;c.Height+=16;w.Persist();
                    var saved=State.Read(w.file);
                    Need(h.Width==old&&Math.Abs(saved.Layouts["clock"].W-c.Width)<0.1&&Math.Abs(saved.Layouts["clock"].X-c.Left)<0.1,"Independent resize or layout save failed");
                    var textScale=w.scales["clock"];var original=textScale.ScaleX;
                    c.Width+=70;c.Height+=25;c.UpdateLayout();Need(textScale.ScaleX>original+0.12,"Text did not scale up");
                    c.Width-=70;c.Height-=25;c.UpdateLayout();Need(Math.Abs(textScale.ScaleX-original)<0.05,"Text did not scale down");
                    w.weather=Json<WeatherResult>("{\"current\":{\"temperature_2m\":24,\"apparent_temperature\":26,\"weather_code\":2,\"is_day\":1},\"daily\":{\"temperature_2m_max\":[29],\"temperature_2m_min\":[16]}}");
                    w.ShowWeather(null);Need(w.degreesText.Text=="24°"&&w.summaryText.Text=="Partly cloudy"&&w.sourceText.Text.Contains("29°"),"Weather rendering failed");
                    var png=Path.Combine(dir,"glass-studio-test.png");
                    var image=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{135,95,190,255},4);
                    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var stream=File.Create(png))encoder.Save(stream);
                    w.s.PhotoPath=png;w.s.FitPhoto=true;w.Build();Need(w.photoFrame.Background is ImageBrush&&((ImageBrush)w.photoFrame.Background).Stretch==Stretch.Uniform,"Local photo or fit failed");
                    var clean=w.tiles["photo"].Content as Grid;
                    Need(clean!=null&&clean.Children.Count==2&&clean.Children[0]==w.photoFrame&&clean.Children[1] is Thumb
                        &&VisualTreeHelper.GetChildrenCount(w.photoFrame)==0&&Double.IsNaN(w.photoFrame.Height)&&clean.ContextMenu!=null,
                        "Photo-only surface still displays surrounding controls or has no menu.");
                    var handle=(Thumb)clean.Children[1];handle.ApplyTemplate();
                    var handleChild=VisualTreeHelper.GetChild(handle,0) as Border;
                    Need(handleChild!=null&&handleChild.Child==null&&((SolidColorBrush)handleChild.Background).Color.A==0,
                        "Resize handle is not invisible.");
                    c=w.tiles["clock"];
                    w.SelectDay(new DateTime(2030,5,7));w.taskInput.Text="Verification task";w.AddTask();
                    Need(w.s.List.Any(t=>t.Day=="2030-05-07")&&w.tasks.Children.Count>1,"Dated task not created");
                    var taskRow=(DockPanel)w.tasks.Children[1];var taskBox=(CheckBox)taskRow.Children[1];taskBox.IsChecked=true;taskBox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    w.drinking[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    w.drinking[3].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Need(w.drinking[0].IsChecked==true&&w.drinking[3].IsChecked==true&&w.drinking[1].IsChecked==false&&w.waterText.Text.StartsWith("2 of"),"Water glasses are not independent");
                    w.drinking[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Need(w.drinking[0].IsChecked==false&&w.drinking[3].IsChecked==true&&w.WaterMask(DateTime.Today.AddDays(1))==0,"Uncheck or next day water failed");
                    w.s.Drinks[Key(DateTime.Today.AddDays(-1))]=3;Need(w.WaterMask(DateTime.Today.AddDays(-1))==7,"Legacy water history not preserved");
                    w.ToggleTimer();Need(w.deadline.HasValue,"Timer did not start");w.ToggleTimer();Need(!w.deadline.HasValue,"Timer did not pause");w.ResetTimer();
                    w.owner=c;var d=w.Settings();d.Loaded+=(q,rr)=>{
                        var form=(StackPanel)((ScrollViewer)d.Content).Content;
                        foreach(var element in form.Children){
                            var combo=element as ComboBox;if(combo!=null)combo.SelectedIndex=2;
                            var panel=element as WrapPanel;if(panel!=null)((CheckBox)panel.Children[5]).IsChecked=true;
                        }
                        ((Button)d.Tag).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    };
                    Need(d.ShowDialog()==true,"Settings failed");w.owner=null;
                    var st=State.Read(w.file);
                    Need(st.Theme==2&&st.Note&&st.GlassChecks[Key(DateTime.Today)]==8&&st.List.Any(t=>t.Done),"Saved settings/inputs not intact");
                    w.Build();Need(w.tiles.Count==8&&w.tiles["note"].IsVisible,"Optional widget did not appear");
                    var waterLayout=w.s.Layouts["water"];waterLayout.Opacity=0;w.Paint(w.tileSurfaces["water"],waterLayout);w.Persist();
                    var glass=(LinearGradientBrush)w.tileSurfaces["water"].Background;
                    Need(glass.GradientStops.All(z=>z.Color.A==0)&&State.Read(w.file).Layouts["water"].Opacity==0,"Independent transparent background failed");
                    File.WriteAllText(Path.Combine(dir,"glass-photo-self-test.txt"),"PASS: responsive text up and down, weather rendering, full-bleed photo with no buttons or title, invisible resize hit area, photo fit, independent layout, tasks, timer, glass toggles, opacity.");
                }catch(Exception ex){File.WriteAllText(Path.Combine(dir,"glass-photo-self-test.txt"),ex.ToString());Environment.ExitCode=1;}
                w.quitting=true;app.Shutdown();};go.Start();
            }
            if(live){
                var until=DateTime.UtcNow.AddSeconds(19);
                var poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
                poll.Tick+=(o,e)=>{
                    bool success=w.weather!=null&&w.weather.Current!=null&&w.weather.Current.Temperature.HasValue
                        &&w.degreesText.Text!="—"&&w.tiles.Count==7&&w.tiles.Values.All(t=>t.IsVisible);
                    if(!success&&DateTime.UtcNow<until)return;
                    poll.Stop();
                    File.WriteAllText(Path.Combine(dir,"glass-photo-startup.txt"),success?
                        "PASS: normal startup opened all seven windows and rendered a real weather response without closing.":
                        "FAIL: the live desktop weather response did not render in time.");
                    Environment.ExitCode=success?0:1;
                    w.quitting=true;app.Shutdown();
                };
                poll.Start();
            }
            app.Run();
        }
    }
}
