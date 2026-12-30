using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using WechIsland.Music;
public static class Program {
 [STAThread] public static int Main(){
  var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};int exit=1;
  app.Startup+=async (_,__)=>{
   Window? backing=null,lens=null;OpticalLayer? optics=null;
   try{
    // Synthetic panel fills the entire region behind our own test lens: no unrelated desktop pixels captured.
    var bg=new Grid();bg.ColumnDefinitions.Add(new ColumnDefinition());bg.ColumnDefinitions.Add(new ColumnDefinition());var a=new Border{Background=new SolidColorBrush(Color.FromRgb(255,174,54))};var b=new Border{Background=new SolidColorBrush(Color.FromRgb(20,156,255))};Grid.SetColumn(b,1);bg.Children.Add(a);bg.Children.Add(b);
    backing=new Window{Width=480,Height=280,Left=50,Top=270,Topmost=true,ShowInTaskbar=false,ShowActivated=false,WindowStyle=WindowStyle.None,Content=bg};backing.Show();
    optics=new OpticalLayer{RefractionStrength=.8,GlassOpacity=.9};
    lens=new Window{Width=290,Height=128,Left=140,Top=340,Topmost=true,ShowInTaskbar=false,ShowActivated=false,WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,Content=optics};lens.Show();
    await Task.Delay(1800);
    Console.WriteLine($"SHADER={optics.ShaderAvailable} LIVE={optics.LiveRefractionAvailable} LUMA={optics.BackgroundLuminance:F3} STATUS={optics.RefractionStatus}");
    exit=optics.ShaderAvailable&&optics.LiveRefractionAvailable&&optics.BackgroundLuminance>.03?0:2;
   }catch(Exception e){Console.WriteLine(e.GetBaseException());}
   finally{optics?.Dispose();lens?.Close();backing?.Close();app.Shutdown();}
  };app.Run();return exit;
 }
}
