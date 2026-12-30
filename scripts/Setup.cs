using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Reflection;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Linq;
using System.Collections.Generic;
#if MUSIC_EDITION
[assembly: AssemblyTitle("WECH ISLAND Music Setup")]
[assembly: AssemblyProduct("WECH ISLAND Music")]
#else
[assembly: AssemblyTitle("WECH ISLAND Setup")]
[assembly: AssemblyProduct("WECH ISLAND")]
#endif
[assembly: AssemblyCompany("WECH")]
[assembly: AssemblyDescription("Per-user installer and maintenance for WECH ISLAND")]
[assembly: AssemblyVersion("1.0.0.0")]

internal static class Installer
{
#if MUSIC_EDITION
    const string Product = "WECH Island Music";
    const string Marker = ".wech-island-music-owned";
    const string Signature = "WECH.ISLAND.MUSIC:7DBDC28D-19BD-4B9F-A252-8B33D2DB7B18";
    const string AppExe = "WECH.Island.exe";
    const string UninstallExe = "WECH-Island-Music-Uninstall.exe";
    const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WECH-Island-Music";
#else
    const string Product = "WECH Island";
    const string Marker = ".wech-island-owned";
    const string Signature = "WECH.ISLAND:8CBA3B91-159D-4DAA-9F7C-471E45CD54C1";
    const string AppExe = "WECH.Island.exe";
    const string UninstallExe = "WECH-Island-Uninstall.exe";
    const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WECH-Island";
#endif
    static readonly string DefaultRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Product);

    [STAThread]
    public static int Main(string[] args)
    {
#if MAINTENANCE
        if(args.Any(a=>a=="--verify-payload")) return 2;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { return Uninstall(); } catch(Exception ex) { MessageBox.Show(ex.Message, Product, MessageBoxButtons.OK, MessageBoxIcon.Error); return 1; }
#else
        if(args.Any(a=>a=="--verify-payload"))
        {
            try { ValidatePayload(); return 0; } catch { return 7; }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new InstallWindow());
        return 0;
#endif
    }

    static string PathEx(string path) { return Path.GetFullPath(path.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
    static bool Under(string root, string path) { return PathEx(path).StartsWith(PathEx(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase); }
    static void EnsurePlainPath(string path)
    {
        DirectoryInfo node = new DirectoryInfo(PathEx(path));
        while(node != null)
        {
            if (node.Exists && (node.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Папка или её родитель — точка перенаправления: " + node.FullName);
            node = node.Parent;
        }
    }
    static bool Owned(string folder)
    {
        try { string file=Path.Combine(folder,Marker); return File.Exists(file) && File.ReadAllText(file,Encoding.UTF8).Trim()==Signature; }
        catch { return false; }
    }
    static void Mark(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,Marker),Signature,new UTF8Encoding(false));
    }
    static void CheckRoot(string root)
    {
        if (String.IsNullOrWhiteSpace(root) || Path.GetPathRoot(root).TrimEnd('\\')==root.TrimEnd('\\'))
            throw new ArgumentException("Выберите отдельную папку, не корень диска.");
        EnsurePlainPath(root);
        if (Directory.Exists(root) && !Owned(root) && Directory.EnumerateFileSystemEntries(root).Any())
            throw new IOException("Папка уже содержит файлы. Выберите отдельную пустую папку.");
    }
    static void CheckTree(string folder)
    {
        EnsurePlainPath(folder);
        var stack=new Stack<string>(); stack.Push(folder);
        while(stack.Count>0)
        {
            var p=stack.Pop();
            foreach(var entry in Directory.EnumerateFileSystemEntries(p))
            {
                var attrs=File.GetAttributes(entry);
                if((attrs & FileAttributes.ReparsePoint)!=0) throw new IOException("Обнаружена точка перенаправления: "+entry);
                if((attrs & FileAttributes.Directory)!=0) stack.Push(entry);
            }
        }
    }
    static void DeleteOwned(string root,string folder)
    {
        if(!Under(root,folder) || !Owned(folder)) throw new IOException("Отказ от удаления неизвестной папки: "+folder);
        CheckTree(folder);
        Directory.Delete(folder,true);
    }
    static void CheckAppStopped(string app)
    {
        var expected=Path.Combine(app,AppExe);
        foreach(var p in Process.GetProcessesByName("WECH.Island"))
        {
            using(p)
            {
                try
                {
                    if(String.Equals(p.MainModule.FileName,expected,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Сначала закройте запущенный WECH ISLAND.");
                }
                catch(System.ComponentModel.Win32Exception) { throw new IOException("Не удалось проверить запущенный экземпляр. Закройте WECH ISLAND и повторите."); }
            }
        }
    }
    static Stream Embedded(string name)
    {
        Stream s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if(s==null) throw new InvalidDataException("Отсутствует ресурс установщика: "+name);
        return s;
    }
    static string ValidateEntry(string stage,ZipArchiveEntry e)
    {
        string rel=e.FullName.Replace('/',Path.DirectorySeparatorChar);
        if(String.IsNullOrWhiteSpace(rel)||Path.IsPathRooted(rel)||rel.IndexOf(':')>=0||
           rel.Split(Path.DirectorySeparatorChar).Any(v=>v==".."||v=="."||v==Marker))
            throw new InvalidDataException("Недопустимый путь в архиве.");
        string dst=Path.GetFullPath(Path.Combine(stage,rel));
        if(!Under(stage,dst)) throw new InvalidDataException("Недопустимый путь в архиве.");
        return dst;
    }
    static void ValidatePayload()
    {
        using(Stream zip=Embedded("App.zip"))
        using(var a=new ZipArchive(zip,ZipArchiveMode.Read))
        {
            if(a.Entries.Count==0 || a.Entries.Count>10000 || !a.Entries.Any(e=>e.FullName==AppExe))
                throw new InvalidDataException("Неверная структура установочного архива.");
            long total=0;
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var stage=Path.Combine(DefaultRoot,"validation");
            foreach(var e in a.Entries)
            {
                var dst=ValidateEntry(stage,e);
                if(!seen.Add(dst)) throw new InvalidDataException("Дублированный путь: "+e.FullName);
                total+=e.Length;
                if(total>1024L*1024L*1024L) throw new InvalidDataException("Архив слишком большой.");
                if(e.Name.Length>0) using(var s=e.Open()) { s.CopyTo(Stream.Null); }
            }
        }
        using(var maint=Embedded("Maintenance.exe"))
        { if(maint.ReadByte()!='M' || maint.ReadByte()!='Z') throw new InvalidDataException("Повреждён деинсталлятор."); }
    }
    static void ExtractPayload(string stage)
    {
        using(Stream zip=Embedded("App.zip"))
        using(var a=new ZipArchive(zip,ZipArchiveMode.Read))
        {
            foreach(var e in a.Entries)
            {
                var dst=ValidateEntry(stage,e);
                if(e.Name.Length==0) { Directory.CreateDirectory(dst); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                using(var input=e.Open()) using(var output=new FileStream(dst,FileMode.CreateNew,FileAccess.Write,FileShare.None)) input.CopyTo(output);
            }
        }
        if(!File.Exists(Path.Combine(stage,AppExe))) throw new InvalidDataException("Исполняемый файл приложения не найден.");
    }
    static string StartMenuDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),Product); } }
    static string DesktopShortcut { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Product+".lnk"); } }
    static object Call(object obj,string name,BindingFlags flags,params object[] args) {return obj.GetType().InvokeMember(name,flags,null,obj,args);}
    static string ShortcutTarget(string path)
    {
        if(!File.Exists(path)) return "";
        object shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        object shortcut=Call(shell,"CreateShortcut",BindingFlags.InvokeMethod,path);
        return (string)Call(shortcut,"TargetPath",BindingFlags.GetProperty);
    }
    static void MakeShortcut(string link,string target)
    {
        if(File.Exists(link) && !String.Equals(ShortcutTarget(link),target,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Не перезаписываю чужой ярлык: "+link);
        Directory.CreateDirectory(Path.GetDirectoryName(link)); object shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        object shortcut=Call(shell,"CreateShortcut",BindingFlags.InvokeMethod,link);
        Call(shortcut,"TargetPath",BindingFlags.SetProperty,target);
        Call(shortcut,"WorkingDirectory",BindingFlags.SetProperty,Path.GetDirectoryName(target));
        Call(shortcut,"Description",BindingFlags.SetProperty,Product);
        Call(shortcut,"Save",BindingFlags.InvokeMethod);
    }
    static void RemoveShortcut(string link,string target)
    {
        if(File.Exists(link)&&String.Equals(ShortcutTarget(link),target,StringComparison.OrdinalIgnoreCase)) File.Delete(link);
    }
    static List<string> Install(string path,bool desktop)
    {
        var warnings=new List<string>(); string root=PathEx(path); CheckRoot(root);
        ValidatePayload(); string app=Path.Combine(root,"app"); string maintenance=Path.Combine(root,"maintenance");
        if(Directory.Exists(app)&&!Owned(app)) throw new IOException("Установочная папка занята чужими файлами.");
        if(Directory.Exists(maintenance)&&!Owned(maintenance)) throw new IOException("Папка обслуживания занята.");
        CheckAppStopped(app);
        Mark(root);
        string stage=Path.Combine(root,"app-stage-"+Guid.NewGuid().ToString("N")); string backup=Path.Combine(root,"app-backup-"+Guid.NewGuid().ToString("N"));
        Mark(stage); bool movedOld=false;
        try
        {
            ExtractPayload(stage);
            if(Directory.Exists(app)){CheckTree(app);Directory.Move(app,backup);movedOld=true;}
            Directory.Move(stage,app);
        }
        catch
        {
            if(movedOld&&!Directory.Exists(app)&&Directory.Exists(backup)) Directory.Move(backup,app);
            if(Directory.Exists(stage)&&Owned(stage)) try{DeleteOwned(root,stage);}catch{}
            throw;
        }
        if(movedOld) try { DeleteOwned(root,backup); } catch(Exception ex) { warnings.Add("Старые файлы сохранены: "+ex.Message); }
        Mark(maintenance);
        string uninstall=Path.Combine(maintenance,UninstallExe), tmp=Path.Combine(maintenance,Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            using(var source=Embedded("Maintenance.exe")) using(var target=new FileStream(tmp,FileMode.CreateNew)) source.CopyTo(target);
            if(File.Exists(uninstall)) File.Replace(tmp,uninstall,null);
            else File.Move(tmp,uninstall);
        }
        catch(Exception ex) { warnings.Add("Деинсталлятор: "+ex.Message); }
        var exe=Path.Combine(app,AppExe);
        try
        {
            MakeShortcut(Path.Combine(StartMenuDir,Product+".lnk"),exe);
            if(desktop) MakeShortcut(DesktopShortcut,exe);
            if(File.Exists(uninstall)) MakeShortcut(Path.Combine(StartMenuDir,"Удалить "+Product+".lnk"),uninstall);
        }
        catch(Exception ex) { warnings.Add("Ярлыки: "+ex.Message); }
        if(File.Exists(uninstall)) try
        {
            using(var k=Registry.CurrentUser.CreateSubKey(RegistryPath))
            {
                k.SetValue("DisplayName",Product); k.SetValue("Publisher","WECH"); k.SetValue("InstallLocation",root);
                k.SetValue("DisplayIcon",exe); k.SetValue("DisplayVersion",FileVersionInfo.GetVersionInfo(exe).FileVersion??"1.0");
                k.SetValue("UninstallString","\""+uninstall+"\""); k.SetValue("NoModify",1,RegistryValueKind.DWord); k.SetValue("NoRepair",1,RegistryValueKind.DWord);
            }
        } catch(Exception ex) { warnings.Add("Список приложений Windows: "+ex.Message); }
        return warnings;
    }
    static int Uninstall()
    {
        string here=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        string root=Path.GetDirectoryName(here);
        if(!Owned(here)||!Owned(root)||!String.Equals(Path.GetFileName(here),"maintenance",StringComparison.OrdinalIgnoreCase))
            throw new IOException("Запустите деинсталлятор из папки установленного WECH ISLAND.");
        string app=Path.Combine(root,"app"), exe=Path.Combine(app,AppExe), uninstall=Path.Combine(here,UninstallExe);
        if(MessageBox.Show("Удалить WECH ISLAND из:\r\n"+root+"?\r\n\r\nЛичные данные и настройки будут сохранены.\r\nУтилита обслуживания останется в папке maintenance.",Product,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return 0;
        CheckAppStopped(app);
        if(Directory.Exists(app)) DeleteOwned(root,app);
        RemoveShortcut(Path.Combine(StartMenuDir,Product+".lnk"),exe);
        RemoveShortcut(DesktopShortcut,exe);
        RemoveShortcut(Path.Combine(StartMenuDir,"Удалить "+Product+".lnk"),uninstall);
        try
        {
            using(var k=Registry.CurrentUser.OpenSubKey(RegistryPath))
            { if(k!=null && String.Equals(Convert.ToString(k.GetValue("InstallLocation")),root,StringComparison.OrdinalIgnoreCase)) {k.Close();Registry.CurrentUser.DeleteSubKeyTree(RegistryPath,false);} }
        }
        catch{}
        MessageBox.Show("Файлы приложения удалены. Настройки и утилита обслуживания сохранены.",Product,MessageBoxButtons.OK,MessageBoxIcon.Information);
        return 0;
    }

    sealed class InstallWindow:Form
    {
        readonly TextBox folder=new TextBox();
        readonly Button browse=new Button(), install=new Button(), close=new Button();
        readonly CheckBox desktop=new CheckBox();
        readonly Label status=new Label();
        bool running;
        public InstallWindow()
        {
            Text="WECH ISLAND • установка"; Width=630; Height=390; StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false; Font=new Font("Segoe UI",10f);
            BackColor=Color.FromArgb(20,23,29); ForeColor=Color.WhiteSmoke;
            try { Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch {}
            var heading=new Label{Text=Product,Font=new Font("Segoe UI",26,FontStyle.Bold),AutoSize=true,Left=24,Top=18,ForeColor=Color.White};
            var sub=new Label{Text="Локальное приложение • бесплатно • без администратора",Left=27,Top=72,Width=560,Height=28,ForeColor=Color.FromArgb(125,214,194)};
            var label=new Label{Text="Папка установки",Left=27,Top=116,AutoSize=true};
            folder.SetBounds(27,142,462,29);folder.Text=DefaultRoot;
            browse.Text="Обзор…";browse.SetBounds(497,141,92,30);
            desktop.Text="Создать ярлык на рабочем столе";desktop.Checked=true;desktop.SetBounds(27,187,560,30);
            status.Text="Настройки Windows изменятся только после подтверждения установки.";status.SetBounds(27,232,558,46);status.ForeColor=Color.LightGray;
            install.Text="Установить";install.SetBounds(352,288,133,38);
            close.Text="Отмена";close.SetBounds(497,288,92,38);
            foreach(var b in new[]{browse,install,close}){b.FlatStyle=FlatStyle.Flat;b.BackColor=Color.FromArgb(37,42,53);b.ForeColor=Color.WhiteSmoke;}
            Controls.AddRange(new Control[]{heading,sub,label,folder,browse,desktop,status,install,close});
            browse.Click+=(s,e)=>{using(var d=new FolderBrowserDialog()){d.Description="Выберите папку для "+Product;if(d.ShowDialog(this)==DialogResult.OK)folder.Text=Path.Combine(d.SelectedPath,Product);}};
            close.Click+=(s,e)=>Close();
            FormClosing+=(s,e)=>{if(running)e.Cancel=true;};
            install.Click+=InstallClicked;
            AcceptButton=install;CancelButton=close;
        }
        async void InstallClicked(object sender,EventArgs ev)
        {
            if(running)return;
            string path; try { path=PathEx(folder.Text); CheckRoot(path); }
            catch(Exception ex){MessageBox.Show(this,ex.Message,Product,MessageBoxButtons.OK,MessageBoxIcon.Error);return;}
            bool addDesktop=desktop.Checked;
            running=true;install.Enabled=browse.Enabled=folder.Enabled=desktop.Enabled=close.Enabled=false;status.Text="Проверка архива и распаковка…";
            try
            {
                var warnings=await Task.Run(()=>Install(path,addDesktop));
                string msg="Установлено:\r\n"+Path.Combine(path,"app")+"\r\n\r\nЗапустить WECH ISLAND?";
                if(warnings.Count>0) msg="Установлено с предупреждениями:\r\n"+String.Join("\r\n",warnings)+"\r\n\r\n"+msg;
                running=false;
                if(MessageBox.Show(this,msg,Product,MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                    Process.Start(Path.Combine(path,"app",AppExe));
                Close();
            }
            catch(Exception ex)
            {
                status.Text="Установка не завершена. Исправьте указанные условия и повторите.";
                MessageBox.Show(this,ex.Message,Product,MessageBoxButtons.OK,MessageBoxIcon.Error);
            }
            finally{running=false;install.Enabled=browse.Enabled=folder.Enabled=desktop.Enabled=close.Enabled=true;}
        }
    }
}
