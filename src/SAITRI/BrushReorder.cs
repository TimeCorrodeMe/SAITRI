using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AtriKeys
{
    internal sealed partial class StudioWindow
    {
        private const string BrushMoveFormat="SAITRI.BrushMove";
        private SaiTool movingBrush;
        private Point brushDragStart;
        private int dragScrollTime;
        private Border insertIndicator;

        private void ClearInsertion()
        {
            if(insertIndicator==null)return;
            ((Panel)insertIndicator.Parent).Children.Remove(insertIndicator);
            insertIndicator=null;
        }

        private void ShowInsertion(Button card,bool after)
        {
            var layout=(BrushCardLayout)card.Content;
            if(insertIndicator==null||insertIndicator.Parent!=layout)
            {
                ClearInsertion();
                insertIndicator=new Border{Width=3,Background=Accent,CornerRadius=new CornerRadius(2),
                    Margin=new Thickness(-5,3,-5,3),IsHitTestVisible=false};
                Grid.SetRowSpan(insertIndicator,2);
                layout.Children.Add(insertIndicator);
            }
            insertIndicator.HorizontalAlignment=after?HorizontalAlignment.Right:HorizontalAlignment.Left;
        }

        private void MovePersonalBrush(SaiTool from,SaiTool to,bool after)
        {
            if(from.Id==to.Id||shelfFilter==ShelfFilter.Recent||choosingPens)return;
            bool favorites=shelfFilter==ShelfFilter.Favorites;
            string collection=shelfFilter==ShelfFilter.Collection?shelfName:null;
            if(!BrushShelf.Move(galleryProfile,from.Id,to.Id,after,favorites,collection))
            {
                BrushMessage(BrushShelf.Error);
                return;
            }
            if(!favorites&&collection==null)orderedBrushes=BrushShelf.Arranged(galleryProfile);
            UpdateBrushResults(true);
            customCards.Reveal(from);
        }

        private void EnableBrushMove(Button card,SaiTool tool)
        {
            card.AllowDrop=true;
            card.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                brushDragStart=e.GetPosition(card);
            };
            card.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
                if(movingBrush!=null||!card.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed||
                    choosingPens||shelfFilter==ShelfFilter.Recent||batchStop!=null)return;
                var delta=e.GetPosition(card)-brushDragStart;
                if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&
                    Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                card.ReleaseMouseCapture();
                e.Handled=true;
                movingBrush=tool;
                dragScrollTime=Environment.TickCount;
                try
                {
                    DragDrop.DoDragDrop(card,new DataObject(BrushMoveFormat,tool.Id.ToString()),DragDropEffects.Move);
                }
                finally
                {
                    movingBrush=null;
                    ClearInsertion();
                }
            };
            card.DragOver+=delegate(object sender,DragEventArgs e){
                if(movingBrush==null||!e.Data.GetDataPresent(BrushMoveFormat))return;
                e.Handled=true;
                e.Effects=DragDropEffects.Move;
                double y=e.GetPosition(customScroll).Y;
                int direction=y<32?-1:y>customScroll.ViewportHeight-32?1:0;
                if(direction!=0&&unchecked(Environment.TickCount-dragScrollTime)>=35)
                {
                    dragScrollTime=Environment.TickCount;
                    customScroll.ScrollToVerticalOffset(customScroll.VerticalOffset+direction*24);
                }
                if(tool.Id==movingBrush.Id){ClearInsertion();return;}
                ShowInsertion(card,e.GetPosition(card).X>=card.ActualWidth/2);
            };
            card.DragLeave+=delegate{ClearInsertion();};
            card.Drop+=delegate(object sender,DragEventArgs e){
                if(movingBrush==null||!e.Data.GetDataPresent(BrushMoveFormat))return;
                e.Handled=true;
                ClearInsertion();
                MovePersonalBrush(movingBrush,tool,e.GetPosition(card).X>=card.ActualWidth/2);
            };
        }
    }
}
