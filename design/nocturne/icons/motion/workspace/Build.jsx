// Run in Illustrator in an empty directory next to Export.jsx. One board per command.
(function(){
    var home=File($.fileName).parent, dest=new File(home.fsName+'/SAITRI-Workspace.ai');
    if(dest.exists)throw Error('Choose an empty directory.');
    var old=app.coordinateSystem,doc,layer,x,y;
    var ink=new RGBColor();ink.red=34;ink.green=91;ink.blue=98;
    function board(index,name){
        x=(index%3)*34;y=24-Math.floor(index/3)*34;
        var b=index===0?doc.artboards[0]:doc.artboards.add([x,y,x+24,y-24]);
        b.name=name;
        layer=index===0?doc.layers[0]:doc.layers.add();
        layer.name=name;
    }
    // The Illustrator note stores translation / rotation / scale, delay and opacity.
    function path(name,coords,weight,closed,move,delay,alpha){
        var p=layer.pathItems.add(),points=[],i,count=coords.length;
        function pt(a,j){return [x+a[j],y-a[j+1]];}
        var last=coords[count-1];
        if(closed&&last.length===6&&coords[0][0]===last[4]&&coords[0][1]===last[5])count--;
        for(i=0;i<count;i++)points.push(pt(coords[i],coords[i].length-2));
        p.setEntirePath(points);p.closed=closed;p.name=name;
        for(i=1;i<coords.length;i++)if(coords[i].length===6){
            p.pathPoints[i-1].rightDirection=pt(coords[i],0);
            p.pathPoints[i%count].leftDirection=pt(coords[i],2);
        }
        p.note=[move||'',delay||'',alpha||''].join('|');
        p.stroked=weight>0;p.filled=weight===0;
        if(p.stroked){
            p.strokeColor=ink;p.strokeWidth=weight;
            p.strokeCap=StrokeCap.ROUNDENDCAP;p.strokeJoin=StrokeJoin.ROUNDENDJOIN;
        }else p.fillColor=ink;
    }
    function dot(name,cx,cy,r,move,delay){
        var h=r*.5523;
        path(name,[[cx,cy-r],[cx+h,cy-r,cx+r,cy-h,cx+r,cy],[cx+r,cy+h,cx+h,cy+r,cx,cy+r],
            [cx-h,cy+r,cx-r,cy+h,cx-r,cy],[cx-r,cy-h,cx-h,cy-r,cx,cy-r]],0,true,move,delay);
    }
    function glint(x,y,r,move,delay,alpha){
        var a=r*.85,b=r*.17;
        path('spark',[[x,y-r],[x+b,y-b,x+b,y-b,x+a,y],[x+b,y+b,x+b,y+b,x,y+r],
            [x-b,y+b,x-b,y+b,x-a,y],[x-b,y-b,x-b,y-b,x,y-r]],0,true,move,delay,alpha);
    }
    try{
        app.coordinateSystem=CoordinateSystem.DOCUMENTCOORDINATESYSTEM;
        doc=app.documents.add(DocumentColorSpace.RGB,24,24);
        board(0,'brush-return');
        path('return',[[8.3,3.8],[3.1,8.5],[8,12.5]],2,false,'-1.1 0');
        path('sweep',[[3.6,8.4],[6.6,8.4],[10.7,8.4,11.7,8.5,13.3,10.2]],1.95,false,'-1.1 0');
        path('handle',[[9.7,14.2],[11.3,11.8,17.6,5.9,20.5,3.8],[21.4,3.1,22,3.7,21.4,4.7],
            [20,7.8,15.1,14.4,13,16.4]],0,true,'-.9 .8 -5 12 14',.06);
        path('ink',[[11.7,17.5],[10.9,20.9,6.1,21.1,3.3,20.3],[6.3,19.2,5.8,15.4,8.6,15.3]],0,true,'-1 .45 -4 10 18',.06);
        board(1,'key-exchange');
        path('east',[[3.6,7.9],[17.9,7.9],[14.6,4.6]],2.05,false,'1.55 0');
        path('wing-east',[[17.9,7.9],[14.6,11.2]],2.05,false,'1.55 0');
        path('west',[[20.4,16.1],[6.1,16.1],[9.4,19.4]],2.05,false,'-1.55 0',.12);
        path('wing-west',[[6.1,16.1],[9.4,12.8]],2.05,false,'-1.55 0',.12);
        board(2,'scheme-keys');
        path('upper',[[6.35,3.1],[17.65,3.1],[20.3,3.1,21.2,4.1,21.2,6.6],[21.2,13.9],
            [21.2,16.4,20.3,17.4,17.65,17.4],[6.35,17.4],[3.7,17.4,2.8,16.4,2.8,13.9],
            [2.8,6.6],[2.8,4.1,3.7,3.1,6.35,3.1]],1.72,true,'0 -.6');
        path('bottom',[[5.3,20.7],[18.7,20.7]],1.72,false,'0 .65 0 12 20.7 1.12 1',.1);
        dot('cap-a',7.1,8.2,1.22,'0 .8',0);
        dot('cap-b',12,8.2,1.22,'0 .8',.13);
        dot('cap-c',16.9,8.2,1.22,'0 .8',.26);
        path('space',[[8.1,12.6],[15.9,12.6]],1.91,false,'0 .65',.2);
        board(3,'scheme-paint');
        path('frame',[[11.75,4.3],[6.6,4.3],[4,4.3,3,5.5,3,7.9],[3,17.1],[3,19.6,4,20.6,6.6,20.6],
            [17.4,20.6],[20,20.6,21,19.6,21,17.1],[21,12.2]],1.76,false,'0 .3');
        path('ridge',[[3.4,16.2],[7.5,11.9],[8.6,10.7,9.7,10.7,10.9,12.1],[14.4,16.3],
            [16.7,14.1],[17.6,13.35,18.4,13.45,19.3,14.3],[20.7,15.7]],1.78,false,'0 -1',.12);
        glint(16.95,6.3,5.3,'.7 -.55 13 16.95 6.3 1.08 1.08',.06);
        board(4,'scheme-line');
        path('nib',[[4.2,19.9],[7,10.8],[14.5,4],[16.2,2.5,17.25,2.5,18.6,3.9],[20.15,5.55],
            [21.55,7.05,21,8.2,19.6,9.4],[12.5,16.1]],1.85,true,'1.1 -1 5 4.2 19.9');
        path('band',[[12.7,5.7],[18.15,10.9]],1.75,false,'1.1 -1 5 4.2 19.9');
        path('split',[[4.6,19.3],[10,13.7]],1.4,false,'1.1 -1 5 4.2 19.9');
        dot('eye',10.1,13.3,1.48,'1.1 -1 5 4.2 19.9');
        path('trail',[[10,20.55],[13.1,18.35,18.8,19.4,22.15,20.65],[19.5,21.5,12.8,21.9,10,20.55]],0,true,
            '0 0 0 10 20.55 1.12 1',.2);
        board(5,'scheme-color');
        path('palette',[[12.5,21.35],[6.25,21.35,2.35,17.7,2.35,12.15],[2.35,6.55,6.35,2.7,11.8,2.7],
            [17.6,2.7,21.8,6.65,21.8,11.25],[21.8,14,20.4,15.05,17.8,15.05],[15.8,15.05],
            [14.4,15.05,13.95,16.05,14.65,17.3],[16.1,19.85,15.25,21.35,12.5,21.35]],1.74,true,'0 0 -7 12 12');
        dot('pink',7.1,14.15,1.58,'.38 .35 0 7.1 14.15 1.18 1.18');
        dot('gold',7.6,8.85,1.58,'-.35 .36 0 7.6 8.85 1.18 1.18',.09);
        dot('mint',12.45,6.95,1.58,'-.68 0 0 12.45 6.95 1.18 1.18',.18);
        dot('azure',16.9,10,1.58,'-.19 -.57 0 16.9 10 1.18 1.18',.26);
        doc.artboards.setActiveArtboardIndex(0);doc.selection=null;
        var opts=new IllustratorSaveOptions();opts.pdfCompatible=true;
        doc.saveAs(dest,opts);
        $.evalFile(new File(home.fsName+'/Export.jsx'));
        return 'Illustrator '+app.version+' | '+doc.artboards.length+' artboards | '+doc.pathItems.length+' paths';
    }finally{
        if(doc)doc.close(SaveOptions.DONOTSAVECHANGES);
        app.coordinateSystem=old;
    }
}());
