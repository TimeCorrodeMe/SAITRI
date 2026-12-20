namespace AtriKeys
{
    // Editable Windows reference sets, never inferred from an executable or SAI.
    // The first edit saves the source links as comments alongside the user's rows.
    internal static class AppCatalog
    {
        internal static string[] Lines(string app)
        {
            switch (app)
            {
                case "photoshop": return new[] {
                    "# https://helpx.adobe.com/content/dam/help/en/photoshop/using/default-keyboard-shortcuts/photoshop-keyboard-shortcuts.pdf",
                    "绘制\tB\t画笔工具组\t画笔、铅笔与混合器画笔\tbrush",
                    "绘制\tE\t橡皮擦工具组\t擦除图像或背景\teraser",
                    "绘制\t[\t减小笔尖\t缩小画笔直径",
                    "绘制\t]\t增大笔尖\t放大画笔直径",
                    "绘制\tF5\t画笔面板\t显示或隐藏画笔面板",
                    "颜色\tI\t吸管工具组\t从图像中取色",
                    "颜色\tG\t渐变与油漆桶\t使用渐变或填充颜色",
                    "选区\tM\t选框工具组\t矩形或椭圆选区",
                    "选区\tL\t套索工具组\t手绘、多边形或磁性套索",
                    "选区\tW\t快速选择工具组\t对象选择、快速选择或魔棒",
                    "视图\tH\t抓手\t拖动画布查看其他区域",
                    "视图\tR\t旋转视图\t调整画布的显示角度"
                };
                default: return new string[0];
            }
        }
    }
}
