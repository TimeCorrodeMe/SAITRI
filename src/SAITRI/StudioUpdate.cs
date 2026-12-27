using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        internal Func<ReleaseInstall,bool> UpdateRequested;
        private UpdatePanel updates;

        private void AddUpdatePanel(StackPanel about)
        {
            if(updates==null)updates=new UpdatePanel(this);
            var old=updates.Parent as Panel;
            if(old!=null)old.Children.Remove(updates);
            about.Children.Add(updates);
        }

        internal void EndUpdate()
        {
            if(updates!=null)updates.Close();
        }

        private sealed class UpdatePanel : StackPanel
        {
            private readonly StudioWindow owner;
            private readonly Version current;
            private readonly TextBlock title,summary,notes,action;
            private readonly Button main,cancel;
            private readonly Border bar;
            private readonly ScaleTransform length=new ScaleTransform(0,1);
            private readonly ScrollViewer report;
            private CancellationTokenSource operation;
            private ReleasePackage latest;
            private ReleaseInstall ready;
            private bool closed;
            private static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;

            internal UpdatePanel(StudioWindow window)
            {
                owner=window;
                current=new Version(typeof(Program).Assembly.GetName().Version.ToString(3));
                Margin=new Thickness(0,16,0,16);
                var row=new DockPanel();
                var commands=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                cancel=MakeButton("取消更新",Label("取消",13,Muted,FontWeights.Medium),Transparent,Hover,Transparent,58,32);
                cancel.Click+=delegate{Cancel();};
                commands.Children.Add(cancel);
                action=Label("",13,OnPrimary,FontWeights.SemiBold);
                main=MakeButton("检查更新",action,Primary,PrimaryHover,Transparent,128,34);
                main.Click+=delegate{Proceed();};
                commands.Children.Add(main);
                DockPanel.SetDock(commands,Dock.Right);row.Children.Add(commands);
                var icon=new Border{Width=44,Height=44,Background=AccentSoft,Child=GuideIcons.Get("release",Accent,24),
                    Margin=new Thickness(0,0,13,0),CornerRadius=new CornerRadius(12)};
                DockPanel.SetDock(icon,Dock.Left);row.Children.Add(icon);
                var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,9,0)};
                title=Label("",15,Ink,FontWeights.SemiBold);
                title.TextTrimming=TextTrimming.CharacterEllipsis;
                summary=Label("",12.5,Muted,FontWeights.Normal);
                summary.Margin=new Thickness(0,4,0,0);summary.TextWrapping=TextWrapping.Wrap;
                info.Children.Add(title);info.Children.Add(summary);
                row.Children.Add(info);
                Children.Add(row);
                var fill=new Border{Background=Primary,CornerRadius=new CornerRadius(2),RenderTransform=length};
                bar=new Border{Height=4,Background=Subtle,Child=fill,CornerRadius=new CornerRadius(2),
                    Margin=new Thickness(0,14,0,0),Visibility=Visibility.Collapsed};
                Children.Add(bar);
                notes=Label("",13,Ink,FontWeights.Normal);
                notes.TextWrapping=TextWrapping.Wrap;notes.LineHeight=22;
                notes.Margin=new Thickness(13,11,16,11);
                report=new ScrollViewer{Content=notes,MaxHeight=210,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false,Visibility=Visibility.Collapsed,
                    Background=Subtle,Margin=new Thickness(0,15,0,0)};
                Children.Add(report);
                Reset(null);
            }

            private void State(string heading,string description,string button,bool busy=false,bool error=false)
            {
                title.Text=heading;title.ToolTip=heading;
                summary.Text=description;summary.Foreground=error?Danger:Muted;
                summary.ToolTip=description;
                AutomationProperties.SetName(this,heading+" · "+description);
                action.Text=button;
                AutomationProperties.SetName(main,button);
                main.IsEnabled=!busy;
                cancel.Visibility=busy||latest!=null?Visibility.Visible:Visibility.Collapsed;
                cancel.IsEnabled=true;
                ((TextBlock)cancel.Content).Text=busy?"取消":latest!=null&&latest.Version<=current?"收起":"取消";
                if(IsVisible&&MotionEnabled)CatalogEntrance(title,3,134);
            }

            private void Reset(string message,bool error=false)
            {
                latest=null;
                bar.Visibility=report.Visibility=Visibility.Collapsed;
                notes.Text="";
                State("SAITRI  "+current,message??"按需检查 GitHub 正式版，下载后可选择何时更新。","检查更新",false,error);
            }

            private void Cancel()
            {
                if(operation!=null)
                {
                    cancel.IsEnabled=false;
                    operation.Cancel();
                    return;
                }
                if(ready!=null){ready.Discard();ready=null;}
                Reset("已取消，当前版本和个人数据保持不变。");
            }

            internal void Close()
            {
                closed=true;
                if(operation!=null)operation.Cancel();
                if(ready!=null&&ready!=Program.Update)ready.Discard();
            }

            private void Review(ReleasePackage release)
            {
                latest=release;
                int diff=latest.Version.CompareTo(current);
                string title=diff>0?"可更新至 "+latest.Version:diff==0?"已是最新版本  "+current:"当前版本  "+current;
                string what=latest.Installed?"安装程序":"便携包";
                if(diff<=0)State(title,"GitHub 正式版  "+latest.Version,"重新检查");
                else if(latest.Url==null)State(title,"尚未提供对应的"+what+"，请稍后再试。","重新检查");
                else State(title,"当前 "+current+"    ·    "+what+"    ·    "+latest.Size,"下载更新");
                notes.Text=latest.Notes;
                report.Visibility=String.IsNullOrWhiteSpace(notes.Text)?Visibility.Collapsed:Visibility.Visible;
                report.ScrollToHome();
                if(IsVisible&&MotionEnabled)CatalogEntrance(report,5,155);
            }

            private void Confirm()
            {
                if(Program.IsPreview||owner.UpdateRequested==null)
                {Cancel();Reset("动效预览下无法替换程序，请正常启动 SATRI。",true);return;}
                if(owner.UpdatingLibrary||owner.PsWorking||owner.samplingBrush||BrushSwitch.Busy||SaiKeySync.Writing)
                {summary.Text="请等待画笔操作和键位写入完成。";return;}
                if(owner.orbitEditors.Values.Any(view=>view.Unsaved))
                {summary.Text="有未保存的选笔布局，请先在「环形选笔」保存或还原。";return;}
                try
                {
                    if(ReleaseInstall.Installed(Root)!=latest.Installed)
                        throw new InvalidOperationException("安装位置已变更，请重新检查。");
                    ready.CheckReady();
                    if(!owner.UpdateRequested(ready)){summary.Text="已暂停退出，仍可继续使用。";return;}
                    main.IsEnabled=cancel.IsEnabled=false;
                }
                catch(Exception ex)
                {
                    summary.Text=ex.GetBaseException().Message;
                    summary.Foreground=Danger;
                }
            }

            private void ShowReady()
            {
                string hint=latest.Installed?"备份原程序后退出，由安装向导在原目录更新。":
                    "备份原程序后退出，替换 7 个发行文件并重新启动。";
                State("已下载  "+latest.Version,hint+"个人数据原样保留。",latest.Installed?"退出并安装":"更新并重启");
                notes.Text="更新位置    "+Root+"\n备份位置    "+Path.Combine(Root,"Backups")+
                    (String.IsNullOrWhiteSpace(latest.Notes)?"":"\n\n"+latest.Notes);
                report.Visibility=Visibility.Visible;
                report.ScrollToHome();
            }

            private async void Proceed()
            {
                if(closed||operation!=null)return;
                if(ready!=null){Confirm();return;}
                bool fetch=latest!=null&&latest.Url!=null&&latest.Version>current;
                var job=operation=new CancellationTokenSource();
                var token=job.Token;
                try
                {
                    if(!fetch)
                    {
                        State("正在检查更新","正在读取 GitHub 正式版信息…","检查中",true);
                        var release=await Task.Run(()=>ReleasePackage.Check(ReleaseInstall.Installed(Root),token));
                        token.ThrowIfCancellationRequested();
                        Review(release);
                        return;
                    }
                    if(Program.IsPreview){Reset("动效预览下仅支持查看版本说明。请正常启动 SATRI 后下载。");return;}
                    State("下载 "+latest.Version,"正在从 GitHub 下载"+(latest.Installed?"安装程序":"便携包")+"…","0%",true);
                    length.BeginAnimation(ScaleTransform.ScaleXProperty,null);length.ScaleX=0;
                    bar.Visibility=Visibility.Visible;
                    var progress=new Progress<double>(p=>{
                        if(job!=operation||job.IsCancellationRequested)return;
                        OrbitArt.Ease(length,ScaleTransform.ScaleXProperty,length.ScaleX,p,105);
                        action.Text=p>=1?"核对版本…":p.ToString("0%");
                    });
                    var package=latest;
                    ready=await Task.Run(delegate{
                        string file=package.Download(token,progress);
                        var plan=new ReleaseInstall(package,Root,file);
                        try{plan.Prepare(token);token.ThrowIfCancellationRequested();return plan;}
                        catch{plan.Discard();throw;}
                    });
                    token.ThrowIfCancellationRequested();
                    ShowReady();
                }
                catch(Exception ex)
                {
                    if(ready!=null){ready.Discard();ready=null;}
                    var reason=ex.GetBaseException();
                    bool cancelled=token.IsCancellationRequested;
                    string message=cancelled?"已取消，当前版本保持不变。":
                        reason is WebException?"无法连接 GitHub，请检查网络或稍后再试。":
                        reason is UnauthorizedAccessException?"无法写入备份，请检查程序所在目录的权限。":
                        reason is InvalidDataException||reason is InvalidOperationException?reason.Message:
                        fetch?"下载未完成，请重新检查更新。":"未能读取版本信息，请稍后再试。";
                    if(!closed)Reset(message,!cancelled);
                }
                finally
                {
                    bar.Visibility=Visibility.Collapsed;
                    if(operation==job)operation=null;
                    job.Dispose();
                }
            }
        }
    }
}
