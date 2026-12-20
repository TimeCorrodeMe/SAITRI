using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private sealed class MaterialEntry
        {
            internal string Name,Description,FileName;
            internal bool Preview;
            internal BitmapSource Image;
            internal InkRecipe Recipe;
            internal Func<MaterialEntry> Reload;
            internal bool Local;
            internal BitmapSource PngSource {get{return Local?StrokePad.Sample(Recipe,""):Image;}}
        }
        private readonly List<Button> materialTabs=new List<Button>();
        private List<MaterialEntry> libraryItems=new List<MaterialEntry>();
        private TextBlock libraryInfo,libraryCount;
        private EmptyState libraryEmpty;
        private TextBox librarySearch;
        private WrapPanel materialCards;
        private ScrollViewer libraryScroll;
        private Grid libraryRoot;
        private string linkedFolder;
        private Button linkFolder,unlinkFolder;
        private string MaterialLink {get{return Path.Combine(DrawingApps.DirectoryPath,"素材目录.txt");}}
        private const int LocalPensTab=2;
        private int materialTab;
        private bool readingMaterials;
        private int libraryToken;
        private bool? pendingMaterial;
        private bool importingAssets;
        private int materialRequest;

        private static MaterialEntry NativeAsset(BrushAsset asset)
        {
            return new MaterialEntry{Name=asset.Name,Description=asset.Description,
                Image=asset.Image,Preview=asset.PreviewOnly};
        }
        private static MaterialEntry LocalAsset(string file,bool pen,string appName)
        {
            var saved=LabStorage.Read(file);
            if(saved.Recipe==null||(!pen&&saved.Recipe.Tip==null))throw new InvalidDataException();
            return new MaterialEntry{Name=saved.Name,Description=pen?
                saved.Recipe.Size.ToString("0.#")+" px · "+appName:"已导入",
                Image=pen?StrokePad.Preview(saved.Recipe,""):saved.Recipe.Tip,Local=pen,
                Recipe=pen?saved.Recipe:null,FileName=file,Preview=saved.PreviewOnly};
        }
        private static long PixelsOf(BitmapSource image)
        {return image==null?0:(long)image.PixelWidth*image.PixelHeight;}
        private static void CacheMaterial(List<MaterialEntry> target,MaterialEntry item,ref long available,Func<MaterialEntry> reload)
        {
            long weight=PixelsOf(item.Image);
            if(item.Recipe!=null)weight+=PixelsOf(item.Recipe.Tip)+PixelsOf(item.Recipe.Texture)+960*416;
            if(weight<=available)available-=weight;
            else
            {
                item.Image=LabStorage.Small(item.Image,184);
                item.Recipe=null;item.Reload=reload;
            }
            target.Add(item);
        }
        private async void WithMaterial(MaterialEntry item,Action<MaterialEntry> apply)
        {
            int request=++materialRequest,token=libraryToken;
            if(item.Reload==null){apply(item);return;}
            libraryInfo.Text="正在读取「"+item.Name+"」…";
            try
            {
                var full=await Task.Run(item.Reload);
                if(request!=materialRequest||token!=libraryToken||currentPage!="materials")return;
                if(full.Name!=item.Name||full.Preview!=item.Preview)throw new InvalidDataException();
                UpdateLibraryInfo();apply(full);
            }
            catch(Exception)
            {
                if(request==materialRequest&&token==libraryToken)libraryInfo.Text="无法载入素材，请刷新文件夹后重试。";
            }
        }

        private void ResetMaterialLibrary(int startTab=0)
        {
            Interlocked.Increment(ref libraryToken);
            materialTab=startTab;
            sections["materials"].View=null;libraryRoot=null;
            libraryItems.Clear();materialTabs.Clear();
            materialCards=null;librarySearch=null;libraryScroll=null;
            pendingMaterial=null;
        }

        private FrameworkElement BuildMaterialLibrary()
        {
            libraryRoot=new Grid{Margin=new Thickness(36,23,19,0),MaxWidth=1120,AllowDrop=true};
            var grid=libraryRoot;
            for(int i=0;i<3;i++)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            grid.RowDefinitions.Add(new RowDefinition());
            var header=new DockPanel{Margin=new Thickness(0,0,16,0)};
            var import=ProfileButton("导入素材",98,true,ImportDialog);import.Height=34;
            import.Content=BrushCommandLabel("import","导入素材",OnPrimary);
            DockPanel.SetDock(import,Dock.Right);header.Children.Add(import);
            var searchBox=new DockPanel{Width=171,Margin=new Thickness(9,0,9,0)};
            searchBox.Children.Add(GuideIcons.Get("search",Muted,16));
            librarySearch=CatalogTextBox("搜索素材","");
            var holder=new Grid();
            var hint=LabText("搜索素材",12.5,Muted);hint.Margin=new Thickness(9,0,0,0);hint.IsHitTestVisible=false;
            holder.Children.Add(librarySearch);holder.Children.Add(hint);searchBox.Children.Add(holder);
            var field=GallerySearchField(searchBox,librarySearch);field.Margin=new Thickness(0,0,10,0);
            DockPanel.SetDock(field,Dock.Right);header.Children.Add(field);
            librarySearch.TextChanged+=delegate{hint.Visibility=librarySearch.Text.Length==0?Visibility.Visible:Visibility.Collapsed;PopulateMaterials();};
            var names=new StackPanel{Orientation=Orientation.Horizontal};
            names.Children.Add(LabText("素材库",26,Ink));
            libraryCount=LabText("",12,Accent);names.Children.Add(CountTag(libraryCount));
            header.Children.Add(names);grid.Children.Add(header);
            var filters=new DockPanel{Margin=new Thickness(0,18,16,0)};
            var refresh=BrushAction("刷新素材","sync",null);
            refresh.Click+=delegate{ReadMaterials(materialTab);};
            DockPanel.SetDock(refresh,Dock.Right);filters.Children.Add(refresh);
            var back=BrushControl("返回画笔编辑器","manage","画笔编辑器",108,delegate{pendingMaterial=null;Navigate("lab");});
            DockPanel.SetDock(back,Dock.Right);filters.Children.Add(back);
            linkedFolder=null;
            try{if(File.Exists(MaterialLink))linkedFolder=File.ReadLines(MaterialLink).FirstOrDefault();}
            catch(Exception e){if(!LabStorage.Recoverable(e))throw;}
            unlinkFolder=BrushAction("取消关联文件夹","close",null);
            unlinkFolder.Click+=delegate{SetMaterialFolder(null);};
            DockPanel.SetDock(unlinkFolder,Dock.Right);filters.Children.Add(unlinkFolder);
            linkFolder=BrushControl("关联素材文件夹","folder","关联文件夹",106,SelectMaterialFolder);
            linkFolder.Margin=new Thickness(0,0,5,0);
            DockPanel.SetDock(linkFolder,Dock.Right);filters.Children.Add(linkFolder);
            var group=new StackPanel{Orientation=Orientation.Horizontal};
            foreach(var text in new[]{"软件素材","已导入","本地画笔"})
            {
                int index=materialTabs.Count;
                var tab=MakeButton(text,LabText(text,13,Muted),Transparent,Hover,Transparent,67,31);
                tab.Margin=new Thickness(0,0,9,0);
                tab.Click+=delegate{ReadMaterials(index);};
                materialTabs.Add(tab);group.Children.Add(tab);
            }
            filters.Children.Add(group);AddAt(grid,filters,1);
            libraryInfo=LabText("",12.5,Muted);libraryInfo.TextWrapping=TextWrapping.Wrap;
            libraryInfo.Margin=new Thickness(1,11,16,14);AddAt(grid,libraryInfo,2);
            materialCards=new WrapPanel();
            libraryScroll=new ScrollViewer{Content=materialCards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
            AddAt(grid,libraryScroll,3);
            materialCards.SizeChanged+=delegate{
                if(materialCards==null||materialCards.ActualWidth<=0)return;
                double w=materialCards.ActualWidth;
                materialCards.ItemWidth=Math.Floor(w/Math.Max(1,Math.Floor(w/200)));
                materialCards.ItemHeight=193;
            };
            libraryEmpty=new EmptyState();AddAt(grid,libraryEmpty,3);
            grid.PreviewDragOver+=delegate(object o,DragEventArgs e){
                e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
            };
            grid.Drop+=delegate(object o,DragEventArgs e){
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths!=null)ImportMaterials(paths);e.Handled=true;
            };
            ReadMaterials(materialTab);
            return grid;
        }

        private void SelectMaterialFolder()
        {
            using(var dialog=new System.Windows.Forms.FolderBrowserDialog{
                Description="为 "+DrawingApps.Name+" 关联一个素材文件夹。只读扫描至两层子文件夹。",
                ShowNewFolderButton=false,SelectedPath=linkedFolder??""})
                if(dialog.ShowDialog(new OwnerHandle(this))==System.Windows.Forms.DialogResult.OK)
                    SetMaterialFolder(dialog.SelectedPath);
        }
        private void SetMaterialFolder(string path)
        {
            try
            {
                if(path==null)File.Delete(MaterialLink);
                else GuideData.WriteTextAtomically(MaterialLink,path);
                linkedFolder=path;
                librarySearch.Clear();
                ReadMaterials(0);
            }
            catch(Exception ex){libraryInfo.Text=ex.GetBaseException().Message;}
        }
        private void PickMaterial(bool texture)
        {
            if(libraryRoot==null&&materialTab==LocalPensTab)materialTab=0;
            Navigate("materials");
            pendingMaterial=texture;
            if(materialTab==LocalPensTab)ReadMaterials(0);
            else {UpdateLibraryInfo();PopulateMaterials();}
        }
        private void UpdateLibraryInfo()
        {
            if(libraryInfo==null)return;
            bool linked=!String.IsNullOrEmpty(linkedFolder);
            linkFolder.Visibility=materialTab==0?Visibility.Visible:Visibility.Collapsed;
            unlinkFolder.Visibility=materialTab==0&&linked?Visibility.Visible:Visibility.Collapsed;
            linkFolder.Content=BrushCommandLabel("folder",linked?"更换文件夹":"关联文件夹",Ink);
            linkFolder.ToolTip=linked?linkedFolder:"只读显示此软件的笔尖、纹理和画笔包";
            libraryInfo.ToolTip=null;
            libraryInfo.Foreground=Muted;
            libraryInfo.Text=pendingMaterial.HasValue&&materialTab!=LocalPensTab?
                "点击素材设为"+(pendingMaterial.Value?"纹理":"笔尖")+"。按 Esc 返回，右键可导出。":
                libraryItems.Count==0?(materialTab==0&&linked?"已关联 "+linkedFolder:""):
                materialTab==LocalPensTab?"点击载入参数副本，当前画布的运笔会保留。":
                materialTab==1?"导入的素材可跨软件使用。右键可导出或移除本地副本。":
                linked?"已关联 "+linkedFolder+"。点击试笔，右键可导出。":
                "点击素材试笔，右键可导出。可拖入 ABR、Brushes.psp 或笔尖图片。";
        }

        private bool HandleLibraryKey(Key key,ModifierKeys modifiers)
        {
            if(key==Key.F&&modifiers==ModifierKeys.Control){librarySearch.Focus();librarySearch.SelectAll();return true;}
            if(key==Key.Escape&&librarySearch.Text.Length>0){librarySearch.Clear();return true;}
            if(key==Key.Escape&&pendingMaterial.HasValue){pendingMaterial=null;Navigate("lab");return true;}
            return false;
        }

        private static IEnumerable<string> SoftwareMaterials(string app,SaiProfile profile)
        {
            if(app!="sai2")return BrushExchange.Discover(app);
            if(profile==null)return Enumerable.Empty<string>();
            return profile.Brushes.SelectMany(p=>new[]{profile.ResolveTip(p),profile.ResolveTexture(p)})
                .Where(p=>!String.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private async void ReadMaterials(int index,string report=null)
        {
            int token=Interlocked.Increment(ref libraryToken);
            readingMaterials=true;
            bool resetQuery=materialTab!=index||report!=null;
            materialTab=index;
            for(int i=0;i<materialTabs.Count;i++)BrushTab(materialTabs[i],i==index);
            libraryItems.Clear();materialCards.Children.Clear();
            if(resetQuery)librarySearch.Clear();
            libraryCount.Text="…";
            libraryEmpty.Show(null,"正在读取素材…");
            var current=DrawingApps.Id;var appName=DrawingApps.Name;
            var folder=index==LocalPensTab?LabStorage.Pens:LabStorage.Materials;
            var customFolder=linkedFolder;
            var profile=DrawingApps.IsSai?GallerySource():null;
            UpdateLibraryInfo();
            int skipped=0;bool limited=false;
            try
            {
                var items=await Task.Run(delegate{
                    var results=new List<MaterialEntry>();
                    long available=20*1024*1024;
                    var files=index==0?BrushExchange.FolderFiles(customFolder).Concat(SoftwareMaterials(current,profile))
                        .Distinct(StringComparer.OrdinalIgnoreCase):LabStorage.Files(folder);
                    foreach(string file in files)
                    {
                        if(token!=Volatile.Read(ref libraryToken))break;
                        if(results.Count>=512){limited=true;break;}
                        try
                        {
                            if(index==0)
                            {
                                int number=0;
                                foreach(var asset in BrushExchange.Read(file))
                                {
                                    if(results.Count>=512){limited=true;break;}
                                    int part=number++;
                                    CacheMaterial(results,NativeAsset(asset),ref available,()=>NativeAsset(BrushExchange.Read(file)[part]));
                                }
                            }
                            else
                            {
                                CacheMaterial(results,LocalAsset(file,index==LocalPensTab,appName),ref available,()=>LocalAsset(file,index==LocalPensTab,appName));
                            }
                        }
                        catch(Exception e){if(!LabStorage.Recoverable(e))throw;skipped++;}
                    }
                    return results;
                });
                if(token!=libraryToken)return;
                readingMaterials=false;
                libraryItems=items;PopulateMaterials();UpdateLibraryInfo();
                if(!String.IsNullOrEmpty(report)){libraryInfo.Text=report;libraryInfo.ToolTip=report;}
                if(skipped>0)libraryInfo.Text+="  跳过 "+skipped+" 个无法解析的文件。";
                if(limited)libraryInfo.Text+="  本页显示前 512 项。";
            }
            catch(Exception ex)
            {
                if(token!=libraryToken)return;
                readingMaterials=false;
                libraryEmpty.Show("folder","读取素材失败",ex.GetBaseException().Message,"重新读取",delegate{ReadMaterials(materialTab);});
                libraryCount.Text="0 项";
            }
        }

        private void PopulateMaterials()
        {
            if(materialCards==null||readingMaterials)return;
            string q=librarySearch.Text.Trim();
            var items=libraryItems.Where(x=>(x.Name+" "+x.Description).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            materialCards.Children.Clear();
            foreach(var item in items)materialCards.Children.Add(MaterialCard(item));
            libraryCount.Text=items.Count+" 项";
            if(items.Count>0)libraryEmpty.Visibility=Visibility.Collapsed;
            else if(q.Length>0)
                libraryEmpty.Show("search","没有匹配的素材","试试笔尖名称或文件名。","清除搜索",
                    delegate{librarySearch.Clear();librarySearch.Focus();});
            else if(materialTab==LocalPensTab)
                libraryEmpty.Show("brush","还没有本地画笔","在编辑器里保存的画笔会出现在这里。","打开编辑器",
                    delegate{pendingMaterial=null;Navigate("lab");});
            else if(materialTab==1)
                libraryEmpty.Show("folder","还没有导入素材","拖入 ABR、Brushes.psp 或图片，供 SAI2 和 Photoshop 工作区共用。","导入素材",ImportDialog);
            else if(!String.IsNullOrEmpty(linkedFolder))
                libraryEmpty.Show("folder","这个文件夹里没有可用素材","可读取 ABR、Brushes.psp 和图片，最多查找两层子文件夹。","更换文件夹",SelectMaterialFolder);
            else
                libraryEmpty.Show("folder","在这里浏览笔尖和纹理","关联素材文件夹，或拖入 ABR、Brushes.psp 和图片。","关联文件夹",SelectMaterialFolder);
            libraryScroll.ScrollToTop();
            if(!librarySearch.IsKeyboardFocusWithin)RevealBrushCards(materialCards,libraryScroll);
        }

        private Button MaterialCard(MaterialEntry item)
        {
            var footer=new DockPanel{Margin=new Thickness(4,9,4,0),VerticalAlignment=VerticalAlignment.Top};
            var tag=LabText(item.Preview?"预览":item.Local?"载入":"试笔",11.5,Accent);
            tag.Margin=new Thickness(6,0,2,0);DockPanel.SetDock(tag,Dock.Right);footer.Children.Add(tag);
            string brief=item.Description.Replace("Photoshop 采样笔尖","采样笔尖").Replace(" × ","×");
            var fields=new StackPanel();fields.Children.Add(LabText(item.Name,14,Ink));fields.Children.Add(LabText(brief,11.5,Muted));
            footer.Children.Add(fields);
            var art=new Image{Source=item.Image,Margin=new Thickness(6),Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(art,BitmapScalingMode.HighQuality);
            var panel=new BrushCardLayout(art,null);
            AddAt(panel,footer,1);
            var button=MakeButton("打开素材 "+item.Name,panel,Transparent,Transparent,Transparent,double.NaN,double.NaN);
            button.BorderThickness=new Thickness(0);
            panel.Track(button);
            button.VerticalContentAlignment=VerticalAlignment.Stretch;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Margin=new Thickness(0,2,16,14);button.ToolTip=item.Name+" · "+item.Description;
            button.Click+=delegate{WithMaterial(item,full=>UseMaterial(full,pendingMaterial));};
            var menu=ThemedMenu();
            Action<string,Action> add=(text,run)=>{
                var command=new MenuItem{Header=text};command.Click+=delegate{run();};menu.Items.Add(command);
            };
            if(!item.Local&&!item.Preview)
            {
                add("设为笔尖",()=>WithMaterial(item,full=>UseMaterial(full,false)));
                add("设为纹理",()=>WithMaterial(item,full=>UseMaterial(full,true)));
            }
            add("导出为 PNG",()=>WithMaterial(item,SaveMaterial));
            if(item.FileName!=null)add("删除本地副本",delegate{
                if(MessageBox.Show(this,"移除「"+item.Name+"」的本地副本？","SAITRI",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                try{File.Delete(item.FileName);ReadMaterials(materialTab);}
                catch(Exception e){libraryInfo.Text=e.Message;}
            });
            button.ContextMenu=menu;
            return button;
        }

        private void UseMaterial(MaterialEntry item,bool? texture)
        {
            if(item.Preview)
            {
                var view=new Image{Source=item.Image,Stretch=Stretch.Uniform,Margin=new Thickness(12)};
                RenderOptions.SetBitmapScalingMode(view,BitmapScalingMode.HighQuality);
                var content=new DockPanel{Margin=new Thickness(20)};
                var title=LabText(item.Name,22,Ink);title.Margin=new Thickness(0,0,0,14);
                DockPanel.SetDock(title,Dock.Top);content.Children.Add(title);
                content.Children.Add(PreviewFrame(view,4));
                var preview=new Window{Owner=this,Title=item.Name+" · 预览图",Background=Paper,Width=520,Height=480,
                    Content=content,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
                preview.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape)preview.Close();};
                preview.ShowDialog();return;
            }
            pendingMaterial=null;
            if(item.Recipe!=null){OpenLab(item.Name,item.Recipe);return;}
            Navigate("lab");
            if(!texture.HasValue&&!SaveDraft())return;
            var pen=labPen.Copy();
            var image=LabStorage.Small(item.Image,1024);
            if(texture==true){pen.Texture=image;if(pen.Grain<1)pen.Grain=60;}
            else
            {
                pen.Tip=image;
                if(!texture.HasValue){pen.Size=96;pen.Spacing=84;pen.Minimum=35;labName.Text=item.Name;}
            }
            SetLabRecipe(pen,!texture.HasValue);
            if(!labPad.HasInk)labPad.Pattern(0);
            if(MotionEnabled)labPad.Replay();
            LabTell("已载入"+(texture==true?"纹理":"笔尖")+"「"+item.Name+"」。");
        }
        private void SaveMaterial(MaterialEntry item)
        {
            var save=new SaveFileDialog{Filter="PNG 图片|*.png",
                FileName=String.Concat(item.Name.Split(Path.GetInvalidFileNameChars()))+".png"};
            try
            {
                if(save.ShowDialog(this)!=true)return;
                BrushExchange.SavePng(save.FileName,item.PngSource);
                libraryInfo.Text="已导出 "+Path.GetFileName(save.FileName);
            }
            catch(Exception e){libraryInfo.Text=e.GetBaseException().Message;}
        }
        private void ImportDialog()
        {
            var d=new OpenFileDialog{Title="导入笔尖与纹理",Filter=BrushExchange.Filter,Multiselect=true,CheckFileExists=true};
            if(d.ShowDialog(this)==true)ImportMaterials(d.FileNames);
        }
        private async void ImportMaterials(string[] files)
        {
            if(importingAssets||files.Length==0)return;
            importingAssets=true;
            var owner=libraryRoot;
            libraryInfo.Text="正在提取笔尖…";
            int good=0,bad=0;
            string message=null;
            try
            {
                await Task.Run(delegate{
                    foreach(string file in files)try
                    {
                        var assets=BrushExchange.Read(file);
                        foreach(var a in assets)
                        {
                            LabStorage.Store(LabStorage.NewFile(LabStorage.Materials),a.Name,new InkRecipe{Tip=a.Image},"",a.PreviewOnly);
                            good++;
                        }
                    }
                    catch(Exception ex){bad++;message=ex.GetBaseException().Message;}
                });
                if(libraryRoot!=owner)return;
                string report="已导入 "+good+" 项"+(bad>0?"，跳过 "+bad+" 个文件。"+message:"");
                if(good==0)libraryInfo.Text=report;
                else ReadMaterials(1,report);
            }
            finally{importingAssets=false;}
        }
    }
}
