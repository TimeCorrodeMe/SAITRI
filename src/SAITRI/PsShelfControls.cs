using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private PsShelf psShelf;
        private ShelfFilter psShelfFilter;
        private Button psFavorites,psRecent,psReturn;

        private FrameworkElement PsShelfBar()
        {
            psShelf=new PsShelf();
            psFavorites=ShelfButton("收藏画笔",104);
            psRecent=ShelfButton("最近使用的画笔",96);
            psReturn=ShelfButton("换回上一支画笔",94);
            psFavorites.Click+=delegate{ChoosePsShelf(ShelfFilter.Favorites);};
            psRecent.Click+=delegate{ChoosePsShelf(ShelfFilter.Recent);};
            psReturn.Click+=delegate{
                if(psShelf.Recent.Count>1&&psOperation==PsOperation.None)SelectPs(psShelf.Recent[1]);
            };
            var bar=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            bar.Children.Add(psFavorites);bar.Children.Add(psRecent);bar.Children.Add(psReturn);
            RefreshPsShelf();
            return bar;
        }

        private void RefreshPsShelf()
        {
            int favorites=psShelf.Favorites.Count;
            ShelfCaption(psFavorites,psShelfFilter==ShelfFilter.Favorites,"收藏  "+favorites,
                favorites==0?"点击画笔卡片上的爱心收藏":"筛选已收藏的画笔，再次点击取消",
                psShelfFilter==ShelfFilter.Favorites?"favorite-full":"favorite");
            ShelfCaption(psRecent,psShelfFilter==ShelfFilter.Recent,"最近  "+psShelf.Recent.Count,
                "通过本页成功切换过的最近 "+BrushShelf.RecentLimit+" 支画笔","clock");
            var previous=psShelf.Recent.Skip(1).FirstOrDefault();
            PreviousCaption(psReturn,previous==null?null:previous.Name+" · "+PsGroupName(previous));
        }

        private void ChoosePsShelf(ShelfFilter filter)
        {
            psShelfFilter=psShelfFilter==filter?ShelfFilter.None:filter;
            RefreshPsShelf();
            PsPopulate(0);
            Rise(psScroll,5,.82);
        }

        private void UpdatePsFavorite(PsCard tile,bool pulse)
        {
            bool saved=psShelf.IsFavorite(tile.Pen);
            var star=tile.Favorite;
            tile.Layout.PinAction(saved,true);
            star.Content=GuideIcons.Get(saved?"favorite-full":"favorite",saved?Accent:Muted,16);
            Tint(star,Control.BackgroundProperty,saved?AccentSoft:Transparent);
            star.ToolTip=(saved?"取消收藏 ":"收藏 ")+tile.Pen.Name;
            AutomationProperties.SetName(star,(string)star.ToolTip);
            AutomationProperties.SetItemStatus(star,saved?"已收藏":"");
            if(pulse&&star.IsVisible)SaitriWindow.PulseFavorite(star.Content as UIElement);
        }

        private void TogglePsFavorite(PsCard tile)
        {
            if(!psShelf.ToggleFavorite(tile.Pen)){PsTell(psShelf.Error,true);return;}
            UpdatePsFavorite(tile,true);
            RefreshPsShelf();
            if(psShelfFilter!=ShelfFilter.Favorites)return;
            double offset=psScroll.VerticalOffset;
            PsPopulate(psIndex);
            psScroll.ScrollToVerticalOffset(offset);
        }

        // Called only after Photoshop acknowledged the selection. A local
        // pencil test or background measurement never enters the history.
        private void PsSelected(PsPreset pen)
        {
            psLast=pen.Key;
            foreach(var tile in psVisible.Values)if(tile.Layout!=null)tile.Layout.Mark(tile.Pen==pen);
            bool recorded=psShelf.Record(pen);
            RefreshPsShelf();
            if(psShelfFilter==ShelfFilter.Recent)PsPopulate(0);
            PsTell("已切换至「"+pen.Name+"」。"+(recorded?"":psShelf.Error),!recorded);
        }
    }
}
