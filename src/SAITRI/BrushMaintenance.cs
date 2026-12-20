using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private DockPanel maintenancePage;
        private bool updatingLibrary;
        internal bool UpdatingLibrary
        {
            get { return updatingLibrary || (brushDetail is ChengmoPanel && ((ChengmoPanel)brushDetail).Writing); }
        }

        private void CloseMaintenance()
        {
            if(maintenancePage==null||updatingLibrary)return;
            brushPage.Children.Remove(maintenancePage);
            maintenancePage=null;
            if(customList!=null)customList.IsEnabled=true;
            if(currentPage=="brushes")AnimateBody(-1);
        }

        private StackPanel MaintenanceView(string title,string subtitle,params Button[] actions)
        {
            if(maintenancePage!=null)brushPage.Children.Remove(maintenancePage);
            var shell=new DockPanel { Background=Paper,LastChildFill=true };
            var panel=new DockPanel { Margin=new Thickness(36,22,36,24),MaxWidth=940 };
            shell.Children.Add(panel);
            var top=new DockPanel {Margin=new Thickness(0,0,0,14)};
            var back=BrushAction("返回我的画笔","back",null);
            back.Click+=delegate{CloseMaintenance();};
            top.Children.Add(back);
            foreach(var action in actions)
            {
                DockPanel.SetDock(action,Dock.Right);
                action.Margin=new Thickness(8,0,0,0);
                top.Children.Add(action);
            }
            var titleText=Label(title,23,Ink,FontWeights.SemiBold);
            titleText.Margin=new Thickness(10,0,8,0);
            titleText.TextTrimming=TextTrimming.CharacterEllipsis;titleText.ToolTip=title;
            top.Children.Add(titleText);
            DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
            var content=new StackPanel();
            MaintenanceNote(content,subtitle,Muted);
            panel.Children.Add(new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false});
            maintenancePage=shell;
            if(customList!=null)customList.IsEnabled=false;
            AutomationProperties.SetName(shell,title);
            Panel.SetZIndex(shell,10);
            brushPage.Children.Add(shell);
            if(currentPage=="brushes")Rise(panel,6,.65);
            return content;
        }

        private static void MaintenanceNote(Panel panel,string text,Brush color)
        {
            var note=Label(text,13,color,FontWeights.Normal);
            note.TextWrapping=TextWrapping.Wrap;
            note.Margin=new Thickness(0,0,10,14);
            panel.Children.Add(note);
        }

        private static void MaintenanceRow(Panel panel,string title,string detail,Button action)
        {
            var top=new DockPanel();
            DockPanel.SetDock(action,Dock.Right);action.Margin=new Thickness(13,0,0,0);top.Children.Add(action);
            var list=new StackPanel();
            var primary=Label(title,14,Ink,FontWeights.SemiBold);
            primary.TextWrapping=TextWrapping.Wrap;list.Children.Add(primary);
            var secondary=Label(detail,12.5,Muted,FontWeights.Normal);
            secondary.Margin=new Thickness(0,6,0,0);secondary.TextWrapping=TextWrapping.Wrap;list.Children.Add(secondary);
            top.Children.Add(list);
            panel.Children.Add(new Border{Background=Surface,BorderBrush=Frame,BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(7),Padding=new Thickness(16,13,16,13),Margin=new Thickness(0,0,9,9),Child=top});
        }

        private async void ShowRelatedBrushes(SaiProfile profile,SaiTool tool)
        {
            if(profile!=galleryProfile||tool==null||updatingLibrary)return;
            var list=MaintenanceView("相似画笔","与「"+tool.Name+"」对照　·　同配方优先，其次是同名画笔。链接不重复计入。");
            var view=maintenancePage;
            var related=await Task.Run(()=>BrushDuplicates.Related(profile,tool));
            if(view!=maintenancePage)return;
            if(related.Length==0)MaintenanceNote(list,"没有找到同名或同配方的其他画笔。",Accent);
            int cursor=0;
            Action next=null;
            var more=ProfileButton("显示更多",105,false,()=>next());
            next=delegate {
                list.Children.Remove(more);
                int limit=Math.Min(related.Length,cursor+12);
                for(;cursor<limit;cursor++)
                {
                    var candidate=related[cursor];
                    var rows=BrushDuplicates.Differences(new[]{tool,candidate}).ToArray();
                    var detail=rows.Length==0?"绘制参数相同":String.Join("\n",rows.Take(4));
                    if(rows.Length>4)detail+="\n还有 "+(rows.Length-4)+" 项差异，可到试笔台查看。";
                    var compare=ProfileButton("对比试笔",94,false,delegate {
                        CloseMaintenance();
                        if(profile==galleryProfile)ShowBrushCompare(profile,new List<SaiTool>{tool,candidate});
                        else BrushMessage("画笔库已更新，请重新选择。");
                    });
                    MaintenanceRow(list,candidate.Name+"　·　"+candidate.Group+"　"+candidate.Keys,detail,compare);
                }
                if(cursor<related.Length)list.Children.Add(more);
            };
            next();
        }

        private async void OpenBrushMaintenance(SaiProfile profile,SaiTool tool)
        {
            if(updatingLibrary||profile==null||profile!=galleryProfile)return;
            if(tool!=null)
            {
                ConfirmMaintenance(profile,tool,null);
                return;
            }
            var backup=ProfileButton("备份当前画笔库",134,true,()=>RunMaintenance(profile,null,null));
            var list=MaintenanceView("备份与恢复",profile.SettingsPath,backup);
            var view=maintenancePage;
            MaintenanceNote(list,"备份普通图层工具、分组、键位和引用的笔尖与纹理。只显示此配置的恢复点。",Muted);
            try
            {
                var history=await Task.Run(()=>BrushArchive.List(profile,BrushArchive.Root));
                if(view!=maintenancePage)return;
                if(history.Length==0)MaintenanceNote(list,"还没有备份。导入、移除或恢复画笔前会自动备份。",Accent);
                foreach(var item in history)
                {
                    var when=File.GetLastWriteTime(Path.Combine(item.Folder,"画笔库.txt")).ToString("yyyy-MM-dd  HH:mm:ss");
                    var restore=ProfileButton("查看恢复",94,false,()=>ConfirmMaintenance(profile,null,item));
                    MaintenanceRow(list,item.Description,when+"　·　"+item.Count+" 支画笔",restore);
                }
            }
            catch(Exception ex){MaintenanceNote(list,ex.GetBaseException().Message,Danger);}
        }

        private void ConfirmMaintenance(SaiProfile profile,SaiTool tool,BrushArchive archive)
        {
            bool remove=tool!=null;
            var action=ProfileButton(remove?"确认移除":"确认恢复",100,true,()=>RunMaintenance(profile,tool,archive));
            var cancel=ProfileButton("取消",74,false,delegate{
                if(remove)CloseMaintenance();else OpenBrushMaintenance(profile,null);
            });
            var panel=MaintenanceView(remove?"从 SAI2 分组移除":"恢复 SAI2 画笔库",profile.SettingsPath,action,cancel);
            if(remove)
            {
                MaintenanceNote(panel,tool.Group+"　/　"+tool.Name+"　·　"+ToolSize(tool),Ink);
                MaintenanceNote(panel,"只移除此位置。保留其他分组、链接和笔尖素材。需要撤销时，在「备份与恢复」选择移除前的备份。",Muted);
            }
            else
            {
                MaintenanceNote(panel,archive.Description+"　·　"+File.GetLastWriteTime(Path.Combine(archive.Folder,"画笔库.txt")).ToString("yyyy-MM-dd  HH:mm:ss"),Ink);
                MaintenanceNote(panel,"当前 "+profile.Brushes.Count+" 支 → 备份 "+archive.Count+" 支。将替换普通图层工具及分组，写回备份里的笔尖和纹理。备份之后的新笔和改动会从当前库移出。",Danger);
            }
            MaintenanceNote(panel,"确认后先备份当前库，操作完成后再启动 SAI2。",Accent);
            if(ChengmoImport.IsSaiRunning)MaintenanceNote(panel,"SAI2 正在运行。请先保存画布并退出，再确认。",Danger);
        }

        private async void RunMaintenance(SaiProfile profile,SaiTool tool,BrushArchive archive)
        {
            if(updatingLibrary)return;
            bool writing=tool!=null||archive!=null;
            if(profile!=galleryProfile||profile!=GallerySource()||ProfileSync.Busy||SaiKeySync.Writing)
            { CloseMaintenance();BrushMessage("画笔库已变化，请刷新后重新选择。");return; }
            if(writing&&ChengmoImport.IsSaiRunning)
            { BrushMessage("请保存画布并退出 SAI2，再确认。");return; }
            MaintenanceView("正在备份画笔库","请稍候…");
            updatingLibrary=true;maintenancePage.IsEnabled=false;
            string status;
            try
            {
                var latest=await Task.Run(()=>{
                    if(archive!=null)archive.Restore(profile,BrushArchive.Root);
                    else if(tool!=null)BrushArchive.Remove(profile,tool,BrushArchive.Root);
                    else BrushArchive.Save(profile,BrushArchive.Root,"手动备份");
                    return writing?SaiProfile.Load(profile.SettingsPath):profile;
                });
                status=archive!=null?"已恢复画笔库":tool!=null?"已从分组移除「"+tool.Name+"」":"已备份当前画笔库";
                if(writing)
                {
                    countedLibrary=null;
                    if(ProfileSync.Linked)ProfileSync.Poll(true);
                    else
                    {
                        int idx=ProfileSync.Candidates.IndexOf(profile);
                        if(idx>=0)ProfileSync.Candidates[idx]=latest;
                        RefreshCustomGallery(); RefreshProfileNotice();
                    }
                }
            }
            catch(Exception ex)
            {
                MaintenanceView("画笔库操作未完成",ex.GetBaseException().Message);return;
            }
            finally {updatingLibrary=false;maintenancePage.IsEnabled=true;}
            CloseMaintenance();
            if(!writing)OpenBrushMaintenance(profile,null);
            BrushMessage(status);
        }
    }
}
