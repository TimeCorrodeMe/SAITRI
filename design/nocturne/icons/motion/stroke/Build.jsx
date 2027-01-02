// Run in an empty stroke folder with ../workspace/Export.jsx available.
(function(){
    var home=File($.fileName).parent, dest=new File(home.fsName+'/SAITRI-Stroke.ai');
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
        board(0,'one-stroke');
        // A tapering stroke curls back round a single raised nib.
        path('loop',[[6.21,5.76],[2.74,7.55,1.54,12.36,3.88,15.62],
            [6.2,18.84,11.22,19.79,15.83,17.49],[18.31,16.27,19.53,14.58,19.19,12.52]],
            1.93,false,'0 .3 -9 11 12 1.05 1.05');
        path('nib',[[8.07,13.42],[9.35,9.24],[15.9,2.69],[18.34,.26,22.09,4.05,19.7,6.45],
            [13.13,13.03],[8.92,14.27],[8.28,14.48,7.87,14.03,8.07,13.42]],0,true,'-1 1 4 10 13');
        glint(17.88,19.34,3.45,'1 -.49 19 17.88 19.34 .87 .87',.12,'1 .79');

        board(1,'one-return');
        // Different lengths on the two arms make the return motion directional.
        path('sweep',[[4.23,10.3],[14.14,10.3],[22.9,10.3,22.58,20.1,15.13,20.1],[12.77,20.1]],
            2.05,false,'-1.07 0 0 15 14 1.02 1');
        path('return',[[8.75,4.64],[3.04,10.3],[8.75,15.98]],2.06,false,'-1.14 0');
        glint(17.7,4.66,3.36,'-.57 .13 21 17.7 4.66 1.1 1.1',.08);

        board(2,'one-eraser');
        path('edge',[[7.31,19.88],[3.15,15.72],[2.16,14.74,2.16,13.26,3.15,12.27],[12.1,3.32],
            [13.1,2.32,14.57,2.34,15.55,3.32],[20.27,8.04],[21.25,9.02,21.25,10.51,20.27,11.49],
            [11.88,19.88]],1.84,true,'-.54 0 -6 10 20');
        path('paper',[[7.88,7.96],[16,16.08]],1.83,false,'-.54 0 -6 10 20');
        path('ground',[[8,19.88],[21.05,19.88]],1.87,false,'0 0 0 10 20 .91 1',.05);
        dot('fleck',19.8,15.92,1.08,'1.29 -1.08',.09);

        board(3,'pen-tune');
        // Calibration dial. Sweep the indicator between the two outer ticks.
        path('rim',[[4.41,17.96],[3.18,16.27,2.61,14.31,2.61,12.55],
            [2.61,7.33,6.79,3.14,12,3.14],[17.21,3.14,21.39,7.33,21.39,12.55],
            [21.39,14.68,20.68,16.45,19.59,17.96]],1.93,false,'0 -.29');
        path('ticks-left',[[5.91,6.09],[7.34,7.72]],1.77,false,'0 -.29');
        path('ticks-centre',[[12,3.28],[12,5.58]],1.77,false,'0 -.29');
        path('ticks-right',[[18.09,6.09],[16.66,7.72]],1.77,false,'0 -.29');
        dot('boss',12,13.38,2.32,'0 0 0 12 13.38 .88 .88');
        path('needle',[[12,13.38],[7.4,11.21]],2.04,false,'0 0 117 12 13.38',.045);
        path('foot',[[9,20.23],[15,20.23]],2.03,false,'0 .1 0 12 20 1.3 1',.04);

        board(4,'pen-reach');
        path('span',[[3.1,15.19],[3.1,19.02],[20.9,19.02],[20.9,15.19]],1.84,false,'0 -.4 0 12 18 1.05 1');
        path('tick',[[12,16.71],[12,19.02]],1.76,false,'0 -.4');
        dot('anchor',4.04,8.07,2.14,'-.37 0 0 4 8 1.08 1.08');
        path('shaft',[[9.1,8.07],[19.87,8.07]],1.94,false,'0 0 0 9.1 8.07 1.12 1');
        path('barb',[[15.87,3.99],[19.94,8.07],[15.87,12.16]],1.94,false,'1.23 0');

        board(5,'pen-steady');
        path('west',[[6.97,4.34],[1.44,7.45,1.44,16.55,6.97,19.66]],1.92,false,'1.29 0 0 7 12 1 .92');
        path('east',[[17.03,4.34],[22.56,7.45,22.56,16.55,17.03,19.66]],1.92,false,'-1.29 0 0 17 12 1 .92');
        glint(12,12,6.31,'0 0 15 12 12 .8 .8',.04);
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
