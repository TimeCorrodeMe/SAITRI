// Embedded ExtendScript. Called through Photoshop.Application.DoJavaScript.
// No document names, paths or pixels are read from the artist's document.
(function(job) {
    var s=stringIDToTypeID;
    function prop(key) {
        var r=new ActionReference();
        r.putProperty(s("property"),s(key));
        r.putEnumerated(s("application"),s("ordinal"),s("targetEnum"));
        return executeActionGet(r);
    }
    function opts() {return prop("tool").getObjectValue(s("currentToolOptions"));}
    function setopts(tool,desc) {
        var d=new ActionDescriptor(),r=new ActionReference();
        r.putClass(s(tool));
        d.putReference(s("null"),r);
        d.putObject(s("to"),s("currentToolOptions"),desc);
        executeAction(s("set"),d,DialogModes.NO);
    }
    function catalog() {
        var list=prop("presetManager").getList(s("presetManager")).getObjectValue(0).getList(s("name"));
        var names=[],tree="",i;
        for(i=0;i<list.count;i++)names.push(encodeURIComponent(list.getString(i)));
        try {tree=prop("brushes").getString(s("brush"));}catch(unsupported){}
        var source=names.join("|")+"\n"+tree;
        var h=5381;
        for(i=0;i<source.length;i++)h=((h*33)^source.charCodeAt(i))|0;
        return {names:names,tree:tree,id:String(h)};
    }
    function supportedTool(tool) {
        return /^(paintbrushTool|pencilTool|eraserTool|smudgeTool|wetBrushTool)$/.test(tool);
    }
    function pick() {
        app.currentTool="paintbrushTool";
        var r=new ActionReference(),d=new ActionDescriptor();
        if(job.panel>0)r.putIndex(s("brush"),job.panel);
        else r.putName(s("brush"),job.name);
        d.putReference(s("null"),r);
        executeAction(s("select"),d,DialogModes.NO);
        if(job.tool && app.currentTool!=job.tool)throw Error("工具类型不符，请刷新画笔。");
        if(job.sample && supportedTool(app.currentTool)) {
            var b=opts().getObjectValue(s("brush")),k=s("sampledData");
            if(b.hasKey(k)&&b.getString(k).toLowerCase()!=job.sample.toLowerCase())
                throw Error("笔尖与保存的预设不符，请刷新。");
        }
    }
    function resize(px) {
        // Setting a bare diameter on the target brush resets sampled tips to a round brush.
        var o=opts(),k=s("brush"),b=o.getObjectValue(k),cls=o.getObjectType(k);
        b.putUnitDouble(s("diameter"),s("pixelsUnit"),px);
        o.putObject(k,cls,b);
        setopts(app.currentTool,o);
    }
    function color(hex) {var v=new SolidColor();v.rgb.hexValue=hex;return v;}
    function box(doc,x,y,w,h,col) {
        doc.selection.select([[x,y],[x+w,y],[x+w,y+h],[x,y+h]]);
        doc.selection.fill(color(col));
        doc.selection.deselect();
    }
    function points(doc,row) {
        function point(x,y,a,b,c,d) {
            var pt=new PathPointInfo();
            pt.kind=PointKind.SMOOTHPOINT;pt.anchor=[x,y];
            pt.leftDirection=[c,d];pt.rightDirection=[a,b];
            return pt;
        }
        var sub=new SubPathInfo();
        sub.closed=false;sub.operation=ShapeOperation.SHAPEADD;
        var nodes=[];
        if(row) {
            for(var i=0;i<row.length;i++)nodes.push(point.apply(null,row[i]));
        } else nodes=[point(88,218,88,218,232,328),point(440,176,298,255,582,97),point(792,165,672,36,792,165)];
        sub.entireSubPath=nodes;
        return doc.pathItems.add("SAITRI", [sub]);
    }
    function stroke(path,tool) {
        path.select();
        var r=new ActionReference(),d=new ActionDescriptor();
        r.putEnumerated(s("path"),s("ordinal"),s("targetEnum"));
        d.putReference(s("null"),r);
        d.putClass(s("using"),s(tool));
        d.putBoolean(s("pressure"),true);
        executeAction(s("stroke"),d,DialogModes.NO);
    }
    function checksum(doc) {
        var h=doc.histogram,sum=0;
        for(var i=0;i<h.length;i++)sum+=h[i]*(i+7)*(i+7);
        return sum;
    }
    function draw(doc) {
        if(app.activeDocument.id!=doc.id)throw Error("临时画布已切换。");
        var tool=app.currentTool;
        if(!supportedTool(tool))throw Error("此工具暂不支持路径描边。");
        app.foregroundColor=color(job.ink);
        app.backgroundColor=color("FFFFFF");
        resize(job.width);
        if(tool=="eraserTool")box(doc,50,40,780,270,job.ink);
        if(tool=="smudgeTool"||tool=="wetBrushTool") {
            var ys=[179,166,99,44,56],colors=["514DB5","8580DF","34B6B5","EFAC72","CE588A"];
            for(var i=0;i<5;i++)box(doc,131+142*i,ys[i],45,148,colors[i]);
        }
        var before=checksum(doc);
        // Lift the pen between strokes so pressure restarts and washes can overlap.
        var rows=job.strokes||[null];
        for(var line=0;line<rows.length;line++) {
            var path=points(doc,rows[line]);
            try {stroke(path,tool);} finally {path.remove();}
        }
        if(app.activeDocument.id!=doc.id||before==checksum(doc))throw Error("画笔没有留下可识别的笔迹。");
        doc.saveAs(new File(job.output),new PNGSaveOptions(),true,Extension.LOWERCASE);
    }
    // Action descriptors never leave the running SATRI process. An option
    // snapshot preserves pressure, size and tip edits made outside SATRI.
    function unpack(bytes) {
        var d=new ActionDescriptor();
        d.fromStream(unescape(bytes));
        return d;
    }
    function equal(a,b) {
        return a.toStream()==b.toStream() || (typeof a.isEqual=="function" && a.isEqual(b));
    }
    function useOptions(tool,settings) {
        if(app.currentTool!=tool)app.currentTool=tool;
        if(app.currentTool!=tool)throw Error("未能返回原工具。");
        if(!equal(opts(),settings))setopts(tool,settings);
        return app.currentTool==tool && equal(opts(),settings);
    }
    function borrow() {
        if(!app.documents.length || !supportedTool(app.currentTool))
            return "ERROR|请先在 Photoshop 画布上选用画笔或橡皮擦。";
        var original=app.currentTool,id=app.activeDocument.id,prior=opts();
        if(job.nativeEraser && original=="eraserTool")return "ERROR|已经在用橡皮擦。";
        if(!job.nativeEraser && job.tool && !supportedTool(job.tool))
            return "ERROR|这支预设不支持临时使用。";
        var saved=escape(prior.toStream());
        if(!equal(unpack(saved),prior))return "ERROR|无法完整保留原画笔参数。";
        var fg=app.foregroundColor,bg=app.backgroundColor,dialogs=app.displayDialogs,done=false;
        try {
            app.displayDialogs=DialogModes.NO;
            if(job.nativeEraser)app.currentTool="eraserTool";
            else pick();
            if(!app.documents.length || app.activeDocument.id!=id ||
                !supportedTool(app.currentTool) || (job.nativeEraser && app.currentTool!="eraserTool"))
                throw Error("无法确认临时工具。");
            var held=opts(),temporary=escape(held.toStream());
            if(!equal(unpack(temporary),held))throw Error("无法核对临时画笔参数。");
            if(original==app.currentTool && equal(prior,held))return "ERROR|已在使用这支笔，无需临时切换。";
            done=true;
            return ["LOAN",id,original,saved,app.currentTool,temporary].join("|");
        } finally {
            try {
                if(!done && app.documents.length && app.activeDocument.id==id)useOptions(original,prior);
                if(app.foregroundColor.rgb.hexValue!=fg.rgb.hexValue)app.foregroundColor=fg;
                if(app.backgroundColor.rgb.hexValue!=bg.rgb.hexValue)app.backgroundColor=bg;
            } finally {app.displayDialogs=dialogs;}
        }
    }
    function giveBack() {
        var v=job.state.split("|");
        if(v.length!=5 || !app.documents.length || String(app.activeDocument.id)!=v[0] ||
            app.currentTool!=v[3] || !supportedTool(v[1]) || !equal(opts(),unpack(v[4])))return "CHANGED";
        return useOptions(v[1],unpack(v[2]))?"RESTORED":"CHANGED";
    }
    function perform() {
        var previous=app.documents.length?app.activeDocument:null,original=app.currentTool;
        var fg=app.foregroundColor,bg=app.backgroundColor,dialogs=app.displayDialogs;
        var ruler=app.preferences.rulerUnits,tmp=null,restore=[],failure="",result="";
        var trial=job.op=="render";
        try {
            app.displayDialogs=DialogModes.NO;
            if(trial) {
                app.preferences.rulerUnits=Units.PIXELS;
                tmp=app.documents.add(880,352,72,"SAITRI · 画笔实测",NewDocumentMode.RGB,DocumentFill.WHITE);
                if((previous&&tmp.id==previous.id)||app.activeDocument.id!=tmp.id){tmp=null;throw Error("无法建立独立实测文档。");}
                tmp.artLayers.add();
            }
            var tools=["paintbrushTool","eraserTool","smudgeTool","wetBrushTool","pencilTool"];
            var count=trial?(job.known?1:tools.length):1;
            if(job.known&&job.tool&&job.tool!="paintbrushTool"&&supportedTool(job.tool)) {
                tools[1]=job.tool;count=2;
            }
            for(var i=0;i<count;i++) {
                app.currentTool=tools[i];
                if(app.currentTool!=tools[i])throw Error("Photoshop 暂时无法切换工具。");
                restore.push([tools[i],opts()]);
            }
            pick();
            if(trial)draw(tmp);
            result="OK|"+app.currentTool;
        } catch(e){result="ERROR|"+e.message;}
        finally {
            if(trial||result.indexOf("OK|")!==0) {
                for(var k=restore.length-1;k>=0;k--) {
                    var pair=restore[k];
                    try {app.currentTool=pair[0];setopts(pair[0],pair[1]);}
                    catch(e){failure="画笔参数";}
                }
                try {app.currentTool=original;} catch(e){failure="原工具";}
                try {app.foregroundColor=fg;app.backgroundColor=bg;} catch(e){failure="颜色";}
            }
            if(tmp)try {tmp.close(SaveOptions.DONOTSAVECHANGES);} catch(e){failure="临时文档";}
            if(trial&&previous)try {if(!app.documents.length||app.activeDocument.id!=previous.id)app.activeDocument=previous;}catch(e){failure="活动文档";}
            if(trial)try {app.preferences.rulerUnits=ruler;}catch(e){failure="标尺单位";}
            try {app.displayDialogs=dialogs;}catch(e){failure="对话框设置";}
        }
        return failure?"STOP|请检查 Photoshop 的"+failure+"，已停止实测。":result;
    }
    try {
        if(job.op=="return")return giveBack();
        if(job.op=="borrow" && job.nativeEraser)return borrow();
        var data=catalog();
        if(job.op=="read")return "OK|"+data.id+"\n"+data.names.join("|")+"\n"+data.tree;
        if(job.signature!=data.id || data.names[job.index-1]!=encodeURIComponent(job.name))
            return "STOP|Photoshop 画笔列表已变化，请刷新。";
        if(job.op=="borrow")return borrow();
        if(job.op!="render"&&job.op!="select")return "ERROR|操作不可用。";
        if(job.op=="select"&&!app.documents.length)return "ERROR|请先在 Photoshop 打开绘画文档。";
        if(app.documents.length&&/typeTool|textTool/i.test(app.currentTool))return "STOP|请先退出文字编辑，切换到画笔后重试。";
        return perform();
    } catch(e){return "ERROR|"+e.message;}
})
