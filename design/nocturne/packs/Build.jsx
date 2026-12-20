// Illustrator. Put this and Export.jsx in a fresh directory and run this file.
// All artwork is native RGB paths. No linked images, fonts or plug-ins.
(function () {
    var folder = File($.fileName).parent;
    var target = new File(folder.fsName + "/SAITRI-Pack-Art.ai");
    if (target.exists) throw Error("Choose a fresh folder.");
    var previous = app.coordinateSystem, doc;
    var foam = "C3ECEB", jade = "9CD9D5", gold = "F1CE92", night = "202C42";
    function color(value) {
        var c = new RGBColor();
        c.red = parseInt(value.slice(0, 2), 16);
        c.green = parseInt(value.slice(2, 4), 16);
        c.blue = parseInt(value.slice(4), 16);
        return c;
    }
    function path(owner, y, data, hex, alpha, width, closed) {
        var p = owner.pathItems.add(), anchors = [], i;
        function xy(a, j) { return [a[j], y - a[j+1]]; }
        for (i=0; i<data.length; i++) anchors.push(xy(data[i],data[i].length-2));
        p.setEntirePath(anchors);
        for (i=1; i<data.length; i++) {
            if (data[i].length != 6) continue;
            p.pathPoints[i-1].rightDirection = xy(data[i],0);
            p.pathPoints[i].leftDirection = xy(data[i],2);
        }
        p.filled = !width; p.stroked = !!width; p.closed = closed;
        if (width) {
            p.strokeWidth = width;
            p.strokeColor = color(hex);
            p.strokeCap = StrokeCap.ROUNDENDCAP;
            p.strokeJoin = StrokeJoin.ROUNDENDJOIN;
        } else p.fillColor = color(hex);
        p.opacity = alpha;
        return p;
    }
    function group(layer, name) {
        var g = layer.groupItems.add();
        g.name = name;
        return g;
    }
    function paint(layer, y, leaves) {
        var orbital = group(layer,"orbits");
        function line(ink, width, alpha, points) { path(orbital,y,points,ink,alpha,width,false); }
        line(jade,.8,34,[[0,54],[120,-10,182,10,256,34],[352,64,436,49,600,5]]);
        line(foam,.55,30,[[0,57],[125,-4,184,14,254,39],[324,65,460,50,600,8]]);
        line(gold,.7,40,[[0,8],[94,54,177,55,258,25],[347,-3,405,16,600,52]]);
        line(jade,.55,26,[[76,52],[172,62,210,7,310,9],[409,11,449,53,536,22]]);
        var strokes = group(layer,"ink");
        function stroke(ink,alpha,points) { path(strokes,y,points,ink,alpha,0,true); }
        function vein(ink,width,alpha,points) { path(strokes,y,points,ink,alpha,width,false); }
        if (leaves) {
            // A paper-cut sprig. The two fine counter-curves continue the leaf axes.
            stroke(jade,74,[[168,45],[226,59,258,40,302,28],[344,13,368,9,414,14],[330,3,271,75,168,45]]);
            stroke(foam,82,[[303,28],[321,7,343,5,363,6],[343,13,334,26,303,28]]);
            stroke(gold,85,[[270,38],[278,16,289,13,306,9],[296,16,294,27,270,38]]);
            stroke(jade,69,[[269,39],[249,16,227,16,216,17],[233,28,247,37,269,39]]);
            stroke(jade,78,[[306,28],[329,27,337,41,362,44],[335,50,320,42,306,28]]);
            stroke(foam,54,[[246,46],[236,36,222,31,194,33],[218,35,218,43,246,46]]);
            stroke(gold,72,[[348,22],[369,19,384,28,403,22],[387,33,369,28,348,22]]);
            vein(gold,.7,72,[[195,49],[250,55,272,36,316,24],[357,14,372,9,405,12]]);
            vein(foam,.9,73,[[268,39],[257,33,256,20,241,10]]);
            vein(foam,.7,70,[[306,29],[331,24,356,41,384,36]]);
            vein(jade,.6,72,[[235,46],[285,45,335,8,380,6]]);
        } else {
            // Sweep the strokes into a single eyelash and keep the lower contour open.
            stroke(foam,78,[[164,43],[222,51,240,3,296,20],[351,39,369,50,427,12],
                [370,62,340,42,293,24],[244,8,219,58,164,43]]);
            stroke(jade,70,[[312,27],[341,41,363,33,385,14],[370,39,345,44,312,27]]);
            stroke(foam,79,[[344,37],[379,42,385,22,403,12],[387,32,383,46,344,37]]);
            stroke(gold,81,[[202,46],[250,3,267,42,319,47],[251,46,249,14,202,46]]);
            stroke(jade,56,[[239,26],[263,33,274,49,305,52],[279,52,256,43,239,26]]);
            vein(foam,.8,78,[[186,45],[235,45,249,-7,306,17],[364,45,398,37,438,11]]);
            vein(gold,.65,57,[[252,15],[278,2,299,16,325,26],[357,40,411,40,444,24]]);
            vein(jade,.65,70,[[204,44],[232,44,249,51,267,50]]);
        }
        var stars = group(layer,"stars");
        function star(x,t,r,c) {
            var a=r*.8, p=a*.17, q=r*.18;
            var item=path(stars,y,[[x,t-r],[x+p,t-q,x+p,t-q,x+a,t],[x+p,t+q,x+p,t+q,x,t+r],
                [x-p,t+q,x-p,t+q,x-a,t]],c,96,0,true);
            item.pathPoints[3].rightDirection=[x-p,y-t+q];
            item.pathPoints[0].leftDirection=[x-p,y-t+q];
        }
        star(148,21,2.3,jade); star(189,30,3.7,gold); star(223,leaves?43:15,2.6,foam);
        star(leaves?262:268,leaves?18:37,4,foam);
        star(leaves?293:320,leaves?44:13,2.7,gold);
        star(leaves?372:366,leaves?16:19,5.6,gold);
        star(413,leaves?36:33,3.2,foam); star(459,18,2,jade);
    }
    try {
        app.coordinateSystem = CoordinateSystem.DOCUMENTCOORDINATESYSTEM;
        doc = app.documents.add(DocumentColorSpace.RGB,600,60);
        doc.artboards[0].name="01   Portrait";
        doc.artboards.add([0,-24,600,-84]).name="02   Practice";
        var bg=doc.layers[0];
        bg.name="Preview   /   Indigo";
        for(var i=0;i<2;i++)
            path(bg,60-i*84,[[0,0],[600,0],[600,60],[0,60]],night,100,0,true);
        bg.locked=true;
        for(i=0;i<2;i++) {
            var layer=doc.layers.add();
            layer.name=i?"practice":"portrait";
            paint(layer,60-i*84,i===1);
        }
        doc.artboards.setActiveArtboardIndex(0);
        doc.selection=null;
        var options = new IllustratorSaveOptions();
        options.pdfCompatible=true;
        doc.saveAs(target,options);
        $.evalFile(new File(folder.fsName+"/Export.jsx"));
        return "Illustrator "+app.version+" / "+doc.artboards.length+" boards / "+doc.pathItems.length+" native paths";
    } finally {
        if(doc)doc.close(SaveOptions.DONOTSAVECHANGES);
        app.coordinateSystem=previous;
    }
}());
