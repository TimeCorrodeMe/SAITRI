using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private const double AppWidth=85;
        private readonly TranslateTransform appSlide=new TranslateTransform();
        private readonly Button[] appButtons=new Button[DrawingApps.All.Length];

        private FrameworkElement AppSelector()
        {
            var track=new Grid();
            track.Children.Add(new Border{Width=AppWidth,Height=28,HorizontalAlignment=HorizontalAlignment.Left,
                CornerRadius=new CornerRadius(5),Background=AccentSoft,RenderTransform=appSlide,IsHitTestVisible=false});
            var choices=new StackPanel{Orientation=Orientation.Horizontal};
            track.Children.Add(choices);
            AutomationProperties.SetName(track,"切换绘画软件");
            for(int i=0;i<DrawingApps.All.Length;i++)
            {
                var app=DrawingApps.All[i];
                var text=Label(app.Id=="sai2"?"SAI2":app.Name,13,Muted,FontWeights.Normal);
                var button=appButtons[i]=MakeButton("切换到 "+app.Name,text,Transparent,Hover,Transparent,AppWidth,28);
                button.ToolTip=app.Support;
                button.Click+=delegate { SwitchWorkspace(app); };
                WindowChrome.SetIsHitTestVisibleInChrome(button,true);
                choices.Children.Add(button);
            }
            return new Border{Child=track,Background=Subtle,CornerRadius=new CornerRadius(7),
                Padding=new Thickness(2),VerticalAlignment=VerticalAlignment.Center};
        }

        private void RefreshAppSelector()
        {
            double from=appSlide.X;
            appSlide.BeginAnimation(TranslateTransform.XProperty,null);
            for(int i=0;i<appButtons.Length;i++)
            {
                bool current=DrawingApps.All[i]==DrawingApps.Current;
                if(current)appSlide.X=i*AppWidth;
                var text=(TextBlock)appButtons[i].Content;
                Tint(text,TextBlock.ForegroundProperty,current?Accent:Muted);
                text.FontWeight=current?FontWeights.SemiBold:FontWeights.Normal;
                AutomationProperties.SetItemStatus(appButtons[i],current?"已选择":"");
            }
            if(IsVisible&&MotionEnabled&&from!=appSlide.X)
                Ease(appSlide,TranslateTransform.XProperty,from,appSlide.X,185);
            sections["brushes"].Navigation.Visibility=DrawingApps.IsSai?Visibility.Visible:Visibility.Collapsed;
            sections["workflow"].Navigation.Visibility=DrawingApps.IsSai?Visibility.Visible:Visibility.Collapsed;
            sections["psbrushes"].Navigation.Visibility=DrawingApps.IsPhotoshop?Visibility.Visible:Visibility.Collapsed;
        }

        private void AddAppSettings(StackPanel settings)
        {
            var group=SettingsSection(settings,"绘画软件");
            var next=DrawingApps.All[DrawingApps.IsSai?1:0];
            var select=ProfileButton("切换到 "+(DrawingApps.IsSai?"Photoshop":"SAI2"),142,false,delegate{SwitchWorkspace(next);});
            SettingsLine(group,DrawingApps.Name,select);
            var note=Label(DrawingApps.Current.Support+"。"+(DrawingApps.IsSai?"":"本地画笔与软件预设分开保存。"),12.5,Muted,FontWeights.Normal);
            note.Margin=new Thickness(0,0,0,12);note.TextWrapping=TextWrapping.Wrap;
            group.Children.Add(note);
            SettingsLine(group,"快捷键计数",Label(Program.IsPreview ? "预览窗口不计数" : "仅绘画画布",12.5,Muted,FontWeights.Normal));
        }

        private void AppChanged()
        {
            string page=currentPage;
            if(page==null)return;
            if(shelfPopup!=null)shelfPopup.IsOpen=false;
            RefreshAppSelector();
            if(catalogRows!=null)
            {
                RefreshSaiKeyButton();
                catalogCategory=null;catalogSearch.Clear();
                RebuildCatalogCategories();RenderCatalog(true,null);
            }
            if(orbitPage!=null)orbitPage.Leave();
            orbitPage=null;
            sections["orbit"].View=null;
            sections["settings"].View=null;
            appearanceOptions.Clear();motionOptions.Clear();
            profileSection=null;quickBrush=null;panelKeys=null;
            DiscardLabView();
            ResetMaterialLibrary();
            currentPage=null;
            Navigate(page);
            if(DrawingApps.IsSai&&brushPage!=null)RefreshCustomGallery();
            AnimateBody();
        }

        private bool ChangeApplication(DrawingApp app,out string error)
        {
            error=null;
            if(app==DrawingApps.Current)return true;
            if(PsWorking){error="请先停止实测或等待 Photoshop 当前操作完成。";return false;}
            if(CatalogEditing){error="请先保存或关闭快捷键编辑。";return false;}
            if(samplingBrush||BrushSwitch.Busy||UpdatingLibrary){error="画笔操作结束后即可切换。";return false;}
            if(!SaveDraft()){error="草稿未保存，请检查目录写入权限。";return false;}
            return DrawingApps.Select(app,out error);
        }

        private void SwitchWorkspace(DrawingApp app)
        {
            if(app==DrawingApps.Current)return;
            if(CatalogEditing){FocusCatalogEditor();return;}
            string error;
            if(!ChangeApplication(app,out error))
                MessageBox.Show(this,error,"SAITRI",MessageBoxButton.OK,MessageBoxImage.Information);
        }
    }
}
