// Adobe Illustrator • rebuild nine native study plates in a fresh directory.
// The master has no raster images, text outlines or linked dependencies.
(function(){
    var folder=File($.fileName).parent,file=new File(folder.fsName+'/SAITRI-Studies.ai');
    if(file.exists)throw Error('Choose an empty directory.');
    var previous=app.coordinateSystem,doc,group,layer,x,y;
    var ids=['sketch','line','fill','shade','blend','soft','dry','glow','iris'];
    var mist='D4F3ED',mint='8DDCD1',teal='4BA3A8',jade='236773',navy='112439',
        rim='679DA9',slate='32506C',blue='A1BEEE',sun='FFDC99',sand='D2975B',
        cream='FFF0D5',rose='F19D99',wine='99566A',violet='736C9A';
    function rgb(s){
        var c=new RGBColor();
        c.red=parseInt(s.slice(0,2),16);c.green=parseInt(s.slice(2,4),16);c.blue=parseInt(s.slice(4),16);
        return c;
    }
    function stack(id){group=layer.groupItems.add();group.name=id;}
    function paint(p,c,alpha,w){
        p.filled=!w;p.stroked=!!w;p.opacity=alpha===undefined?100:alpha;
        if(w){
            p.strokeColor=rgb(c);p.strokeWidth=w;
            p.strokeCap=StrokeCap.ROUNDENDCAP;p.strokeJoin=StrokeJoin.ROUNDENDJOIN;
        }else p.fillColor=rgb(c);
    }
    function dot(c,x0,y0,r,alpha,w){
        paint(group.pathItems.ellipse(y-y0+r,x+x0-r,2*r,2*r),c,alpha,w);
    }
    // Expand shorthand quadratics into Illustrator's cubic control points.
    function path(c,d,alpha,w){
        var a=d.match(/[MLQCZ]|-?(?:\d+\.?\d*|\.\d+)/g),i=1;
        function point(){return [x+Number(a[i++]),y-Number(a[i++])];}
        function twoThird(p,q){return [(p[0]+2*q[0])/3,(p[1]+2*q[1])/3];}
        var v=[point()],out=[],inside=[],closed=false;
        while(i<a.length){
            var cmd=a[i++],j=v.length-1,start=v[j],p,q,end;
            if(cmd==='Z'){closed=true;break;}
            if(cmd==='L'){end=point();p=start;q=end;}
            else if(cmd==='Q'){var mid=point();end=point();p=twoThird(start,mid);q=twoThird(end,mid);}
            else if(cmd==='C'){p=point();q=point();end=point();}
            else throw Error('Unsupported path '+cmd+' in '+d);
            out[j]=p;
            if(a[i]==='Z'&&end[0]===v[0][0]&&end[1]===v[0][1]){inside[0]=q;closed=true;break;}
            inside[v.length]=q;v.push(end);
        }
        var art=group.pathItems.add();art.setEntirePath(v);art.closed=closed;
        for(var j=0;j<v.length;j++){
            if(out[j])art.pathPoints[j].rightDirection=out[j];
            if(inside[j])art.pathPoints[j].leftDirection=inside[j];
        }
        paint(art,c,alpha,w);
    }
    function gem(c,cx,cy,r){
        var points=['M',cx,cy-r,'Q',cx+r*.15,cy-r*.12,cx+r*.78,cy,
            'Q',cx+r*.14,cy+r*.12,cx,cy+r,'Q',cx-r*.14,cy+r*.12,cx-r*.78,cy,
            'Q',cx-r*.15,cy-r*.12,cx,cy-r,'Z'];
        path(c,points.join(' '));
    }
    function ground(){
        stack('orbit');
        dot(navy,48,48,43);
        dot(slate,48,48,39,61);
        dot(rim,48,48,42,92,1.1);
        path(mint,'M9 46C10 27 25 13 41 10',69,1.1);
        path(sun,'M56 86C72 83 84 71 86 56',88,1.6);
        path(teal,'M15 68Q31 80 48 78Q72 76 83 56Q73 86 43 85Q26 84 15 68Z',23);
        gem(mint,15,22,3);dot(sun,72,18,1.4);
        dot(blue,19,68,1.1);dot(mint,73,68,1.3);
        stack('tool');
    }

    function sketch(){
        path(teal,'M17 60Q28 31 52 27Q29 35 17 60Z');
        path(mint,'M22 67Q38 56 61 65Q44 60 22 69Z');
        path(mist,'M23 70Q52 56 79 69Q54 62 23 70Z');
        path(rim,'M37 72L46 65',78,1.35);
        path(rim,'M45 73L54 65',78,1.35);
        path(rim,'M53 74L61 66',78,1.35);
        path(rim,'M61 74L68 68',78,1.35);
        path(cream,'M22 67L31 47L44 58Z');
        path(mist,'M31 47L54 16Q59 14 67 22L70 28L44 58L39 52L36 53Z');
        path(mint,'M35 49L60 18L65 21L39 54Z');
        path(teal,'M39 54L65 21Q70 25 70 28L44 58Z');
        path(sun,'M50 21Q60 21 66 33L69 29Q65 16 54 16Z');
        path(rose,'M54 16L59 10Q70 8 76 20L70 28Q64 17 54 16Z');
        path(wine,'M66 20L72 14Q76 17 76 20L70 28Q69 23 66 20Z');
        path(jade,'M22 67L26 57L31 63Z');
        stack('gleam');
        path(cream,'M35 45L51 26L39 43Z');
        gem(sun,28,30,8);gem(mint,73,48,4);
    }
    function linePen(){
        path(teal,'M13 70C26 75 43 62 55 62C73 61 73 47 81 43C74 56 79 65 58 65C40 65 21 80 13 70Z');
        path(mist,'M14 71C31 87 54 53 77 67C55 60 32 87 14 71Z');
        path(jade,'M40 27L70 23L65 50L26 67Z');
        path(sun,'M26 67L35 31Q48 29 55 20L72 35Q62 44 62 53Z');
        path(cream,'M26 67L35 31Q48 29 55 20L62 27Z');
        path(sand,'M27 66L59 48Q58 39 69 32L73 35Q62 44 62 53Z');
        path(navy,'M25 68L44 43L48 45Z');
        dot(navy,47,43,4.4);dot(mint,47,43,1.8);
        path(mint,'M51 22L56 15Q69 9 79 30L72 38Q65 26 51 22Z');
        path(teal,'M53 18L60 10Q77 10 83 25L77 32Q71 17 53 18Z');
        path(slate,'M57 21Q67 21 74 33Q66 25 57 21Z');
        stack('gleam');gem(mist,22,45,6.5);gem(sun,29,23,3.6);
        path(cream,'M37 33Q48 31 54 25L38 39Z');
    }
    function baseCoat(){
        path(teal,'M13 50Q21 37 33 41L77 56L70 71L60 67L55 73L27 63Q19 61 13 50Z');
        path(mint,'M17 47Q21 45 39 49L76 58L70 66L26 57Q20 55 17 47Z');
        path(jade,'M19 55L54 61L50 66L26 61Z');
        path(cream,'M48 30L58 11Q66 7 72 15Q73 21 65 24L57 36Z');
        path(sand,'M54 32Q63 20 71 16Q72 21 65 25L58 36Z');
        dot(slate,65,16.5,2);
        path(sun,'M37 20Q53 22 72 40L63 52L28 32Z');
        path(sand,'M34 24L31 28L65 48L68 44Z');
        path(mist,'M27 31L64 51Q59 70 33 70Q38 66 39 64Q26 68 15 59Q14 45 27 31Z');
        path(teal,'M31 33L58 48Q51 66 27 62Q14 60 16 52L31 57Q40 57 45 48Z');
        path(mint,'M26 32L44 42Q38 57 17 57Q24 50 26 32Z');
        path(jade,'M47 61Q53 58 57 49L60 51Q54 60 47 61Z');
        stack('gleam');gem(sun,74,66,6);gem(mist,21,29,4);
        path(cream,'M37 22L59 33Q40 24 37 26Z');
    }
    function shade(){
        path(violet,'M13 55L47 34L83 54L47 78Z');
        path(blue,'M13 55L48 68L83 54L47 78Z');
        path(mint,'M16 45L42 20L80 36L48 63Z');
        path(teal,'M16 45L40 37L48 63Z');
        path(jade,'M40 37L80 36L48 63Z');
        path(cream,'M16 45L34 28L61 19L80 36L40 37Z');
        path(sun,'M40 37L61 19L80 36Z');
        path(mist,'M16 45L34 28L61 19L40 37Z');
        path(sand,'M41 37L60 20L69 35Z',70);
        path(blue,'M48 63Q58 49 64 39L77 38Z',85);
        path(navy,'M16 45L40 37L80 36',67,1.1);
        path(navy,'M40 37L48 63',67,1.1);
        stack('gleam');gem(mist,29,20,6);gem(sun,72,62,5);dot(cream,42,37,2.4);
    }
    function blend(){
        path(teal,'M15 55Q35 78 80 51Q74 80 40 79Q22 75 15 55Z',69);
        path(mist,'M11 51C30 59 65 56 85 48Q61 63 11 51Z',43);
        path(rose,'M39 13C37 31 19 37 20 49C20 64 40 69 52 56C67 37 44 24 39 13Z');
        path(wine,'M39 13Q60 36 52 56L40 63Q51 45 39 13Z');
        path(mint,'M60 24C52 40 35 44 34 58C34 74 56 77 68 65C80 50 66 39 60 24Z');
        path(teal,'M60 24Q76 58 44 72Q65 77 73 60Q77 47 60 24Z');
        path(sun,'M34 58C35 50 43 44 51 37Q61 57 36 63Z');
        path(cream,'M25 47Q26 40 37 30Q32 38 30 48Q28 53 25 47Z');
        path(mist,'M41 66Q53 71 65 56Q56 75 41 66Z');
        stack('gleam');gem(sun,72,31,6);gem(mist,22,66,4.5);dot(rose,70,23,1.7);
    }
    function soft(){
        dot(rose,39,54,26,13);dot(rose,39,54,20,21);dot(rose,39,54,14,32);
        dot(rose,39,54,9,57);dot(cream,40,53,4,92);
        path(blue,'M23 49Q25 24 53 24Q25 35 23 49Z');
        path(mist,'M37 32C63 11 83 35 78 49Q72 26 37 32Z');
        path(mint,'M13 63C39 90 70 56 83 27Q79 67 52 75Q28 82 13 63Z');
        path(teal,'M25 73Q55 81 77 52Q62 90 25 73Z');
        var specks=[[29,43,2.7],[18,50,1.5],[27,59,1.9],[47,40,3.1],[53,52,1.6],[60,46,2.3],[63,33,1.6],[66,52,1.5],[37,67,1.2],[19,40,1.1],[51,61,1.9]];
        for(var i=0;i<specks.length;i++)dot(i%2===0?rose:cream,specks[i][0],specks[i][1],specks[i][2]);
        stack('gleam');gem(sun,60,23,8);gem(cream,39,54,8);gem(mist,67,63,4);
    }
    function dry(){
        path(sand,'M16 67L45 72Q54 66 79 63L68 69L81 67L63 74L38 77L43 74Z');
        path(rose,'M17 61Q36 71 70 63L57 68L37 70L40 68L25 66Z');
        path(mint,'M44 39L65 13Q72 10 77 18L54 46Z');
        path(teal,'M48 42L76 15Q81 20 73 27L55 45Z');
        path(sun,'M33 27L65 47L58 57L25 37Z');
        path(cream,'M32 30L56 44L29 34Z');
        path(sand,'M28 34L62 50L58 57L24 38Z');
        path(cream,'M24 37L59 56Q53 68 28 69L35 65L17 68L24 62L12 62Q23 51 24 37Z');
        path(sand,'M28 39L40 46Q36 61 14 66L22 59L12 62Q23 55 28 39Z');
        path(wine,'M29 42L32 44L21 58L25 50Z');
        path(navy,'M32 66Q43 56 44 48L47 50Z');
        path(sand,'M38 65L55 55L53 59Z');
        path(cream,'M19 71L31 69',90,1.2);
        path(cream,'M51 73L76 70',90,1.2);
        path(cream,'M61 58L78 53',90,1.2);
        stack('gleam');gem(mint,28,21,6);gem(sun,73,43,4);dot(rose,76,56,1.2);
    }
    function glow(){
        path(blue,'M13 33Q22 19 42 19Q20 26 13 33Z');
        path(teal,'M11 50C34 9 63 83 85 44C72 91 35 28 11 50Z');
        path(mint,'M11 48C36 3 63 75 85 42C57 68 38 12 11 48Z');
        path(cream,'M18 39C41 12 65 66 80 32C73 75 37 19 18 39Z');
        path(sun,'M14 61C43 26 47 83 81 57C66 93 33 39 14 61Z');
        path(cream,'M18 58Q32 45 55 61Q70 68 80 58Q68 72 47 60Q31 49 18 58Z');
        path(rose,'M22 68C40 55 47 79 61 78C45 84 38 62 22 68Z');
        stack('gleam');gem(sun,57,29,18);gem(cream,57,29,9);gem(mist,34,52,7);gem(sun,75,68,5);
    }
    function iris(){
        path(blue,'M15 45C33 22 59 18 82 35Q52 22 15 45Z');
        path(cream,'M12 49Q41 13 86 37L76 40Q54 27 12 49Z');
        path(mist,'M17 51C37 37 51 34 75 42Q58 80 17 51Z');
        dot(jade,49,51,17);
        path(blue,'M34 56Q45 65 64 53Q61 67 47 68Q36 66 34 56Z');
        path(mint,'M34 53Q45 65 65 48Q61 62 47 64Q36 62 34 53Z');
        dot(navy,49,49,10);
        path(navy,'M29 44Q57 21 79 40L89 36L80 47Q51 32 29 44Z');
        path(mint,'M15 50Q46 15 79 38L89 33L80 43Q51 29 15 50Z');
        path(teal,'M18 55C37 72 65 74 76 50Q63 79 39 71Q24 67 18 55Z');
        path(sun,'M30 67Q45 76 61 68Q47 84 30 67Z');
        stack('gleam');gem(cream,56,42,13);gem(sun,42,57,6);dot(cream,63,57,2.1);gem(mint,28,30,4.5);
    }
    try{
        app.coordinateSystem=CoordinateSystem.DOCUMENTCOORDINATESYSTEM;
        doc=app.documents.add(DocumentColorSpace.RGB,96,96);
        var artists=[sketch,linePen,baseCoat,shade,blend,soft,dry,glow,iris];
        for(var i=0;i<ids.length;i++){
            x=(i%3)*112;y=96-Math.floor(i/3)*112;
            var board=i===0?doc.artboards[0]:doc.artboards.add([x,y,x+96,y-96]);
            board.name=ids[i];layer=i===0?doc.layers[0]:doc.layers.add();layer.name=ids[i];
            ground();artists[i]();
        }
        doc.artboards.setActiveArtboardIndex(0);doc.selection=null;
        var options=new IllustratorSaveOptions();options.pdfCompatible=true;
        doc.saveAs(file,options);
        $.evalFile(new File(folder.fsName+'/Export.jsx'));
        return 'Illustrator '+app.version+' | '+doc.artboards.length+' boards | '+doc.pathItems.length+' paths';
    }finally{
        if(doc)doc.close(SaveOptions.DONOTSAVECHANGES);
        app.coordinateSystem=previous;
    }
}());
