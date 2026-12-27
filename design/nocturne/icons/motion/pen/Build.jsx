// Run in an empty pen folder with ../workspace/Export.jsx available.
(function(){
    var home=File($.fileName).parent, dest=new File(home.fsName+'/SAITRI-Pen.ai');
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
        board(0,'pen-side');
        // A recessed rocker in the barrel. The pair of rays respond to the press.
        path('body',[[3.15,20.86],[4.87,14.56],[15.59,3.84],[18.54,.91,23.09,5.46,20.16,8.41],
            [9.44,19.13]],1.91,true,'.32 -.32 -4 4 20');
        path('collar',[[5.62,14.12],[9.89,18.39]],1.74,false,'.32 -.32 -4 4 20');
        path('side-switch',[[10.7,13.3],[14.08,9.92]],2.46,false,'-.69 -.5 -4 4 20',.045);
        path('press',[[15.7,17.16],[16.98,19.86]],1.76,false,'-.58 -.98 -9 16 18',0,'0.86 1');
        path('echo',[[18.05,14.54],[20.98,15.52]],1.76,false,'-1.35 -.33 8 18 15',.1,'0.86 1');

        board(1,'pen-tap');
        // The mark dips while the two elliptical ripples spread out.
        path('wave',[[7.4,12.43],[4.69,13.06,2.81,14.24,2.81,15.89],
            [2.81,18.54,6.87,20.49,12,20.49],[17.13,20.49,21.19,18.54,21.19,15.89],
            [21.19,14.24,19.31,13.06,16.6,12.43]],1.86,false,'0 .15 0 12 16 1.085 1.06',.1,'1 .69');
        path('touch',[[8.81,15.31],[10.67,16.18,13.33,16.18,15.19,15.31]],1.91,false,'0 .45 0 12 16 1.32 1',.13);
        path('point',[[8.85,7.66],[8.85,3.63],[8.85,2.3,15.15,2.3,15.15,3.63],[15.15,7.66],
            [12.76,12.08],[12.51,12.62,11.49,12.62,11.24,12.08]],0,true,'0 1.57');

        board(2,'pen-hold');
        path('crown',[[9.3,2.48],[14.7,2.48]],2.05,false,'0 .86');
        path('face',[[12,6.18],[16.3,6.18,19.7,9.61,19.7,13.85],[19.7,18.06,16.3,21.5,12,21.5],
            [7.7,21.5,4.3,18.06,4.3,13.85],[4.3,9.61,7.7,6.18,12,6.18]],1.89,true,'0 0 0 12 13.85 1.05 1.05');
        dot('axis',12,13.83,1.77,'0 0 0 12 13.83 .86 .86');
        path('hand',[[12,13.83],[12,9.34]],1.9,false,'0 0 98 12 13.83',.04);
        path('lug',[[18.99,6.53],[20.12,5.34]],1.8,false,'.48 -.52');

        board(3,'pen-flick');
        path('tail',[[2.74,19.99],[5.86,10.93,13.24,9.78,17.71,6.02]],2.12,false,'1.01 -1.11');
        path('head',[[11.69,4.84],[20.3,4.02],[18.54,12.11],[16.16,7.82]],0,true,'1.01 -1.11');
        path('wake',[[7.8,20.16],[9.24,16.98,11.63,15.12,15.1,13.62]],1.83,false,'1.37 -.95 0 8 20 .77 .81',.035);
        glint(5.32,6.37,3.78,'-.31 -.48 22 5.32 6.37 .83 .83',.1);

        board(4,'orbit-size');
        path('rim',[[19.59,10.67],[21.22,17.45,13.45,23.19,7.5,19.56],[1.77,16.08,2.73,7.7,8.37,5.38],
            [10.06,4.66,11.28,4.62,12.87,4.93]],1.87,false,'0 0 0 11.8 12.74 1.1 1.1');
        dot('anchor',11.86,12.7,1.81,'0 0 0 11.86 12.7 .76 .76');
        path('shaft',[[12.12,12.43],[20.2,4.22]],1.86,false,'.83 -.83',.07);
        path('arrow',[[15.92,3.88],[20.56,3.88],[20.56,8.52]],1.86,false,'.83 -.83',.07);

        board(5,'orbit-zone');
        for(var i=0;i<4;i++){
            var a=i*Math.PI/2,c=Math.cos(a),s=Math.sin(a);
            function turn(x,y){return [12+c*x-s*y,12+s*x+c*y];}
            path('limit-'+(i+1),[turn(-4.61,-8.12),turn(-1.9,-9.92).concat(turn(1.9,-9.92),turn(4.61,-8.12))],
                1.9,false,'0 0 16 12 12 .86 .86',.035*i);
        }
        dot('zone',12,12,4.18,'0 0 0 12 12 1.19 1.19',.03);
        doc.artboards.setActiveArtboardIndex(0);doc.selection=null;
        var opts=new IllustratorSaveOptions();opts.pdfCompatible=true;
        doc.saveAs(dest,opts);
        $.evalFile(new File(home.parent.fsName+'/workspace/Export.jsx'));
        return 'Illustrator '+app.version+' | '+doc.artboards.length+' artboards | '+doc.pathItems.length+' paths';
    }finally{
        if(doc)doc.close(SaveOptions.DONOTSAVECHANGES);
        app.coordinateSystem=old;
    }
}());
