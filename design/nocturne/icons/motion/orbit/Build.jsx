// Run in an empty orbit folder with ../workspace/Export.jsx available.
(function(){
    var home=File($.fileName).parent, dest=new File(home.fsName+'/SAITRI-Orbit.ai');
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
        board(0,'orbit');
        // Six curved petals around the pen point. Keep a distinct aperture at 16 px.
        function wheel(i){
            var a=i*Math.PI/3,c=Math.cos(a),s=Math.sin(a);
            function spin(x,y){return [12+c*x-s*y,12+s*x+c*y];}
            function curve(x,y,u,v,h,k){return spin(x,y).concat(spin(u,v),spin(h,k));}
            path('petal-'+(i+1),[spin(-.45,-3.4),curve(-3.1,-5.25,-2.8,-7.6,0,-10.15),
                curve(2.45,-8.5,3.45,-5.5,-.45,-3.4)],0,true,'0 0 24 12 12 1.055 1.055',i*.043);
        }
        for(var i=0;i<6;i++)wheel(i);
        dot('pivot',12,12,1.75,'0 0 0 12 12 .66 .66');
        board(1,'orbit-pin');
        path('plate',[[7.35,4.25],[19.8,4.25],[19.8,16.7],[16.6,13.65],[10.6,16.4],
            [7.6,13.35],[10.4,7.5]],1.86,true,'-.72 .75 -5 12 12');
        path('needle',[[8.65,15.32],[3.45,20.6]],2.08,false,'-.7 .7');
        path('reflection',[[13.3,7.8],[16.4,7.8]],1.53,false,'-.37 1',.07);
        board(2,'orbit-turn');
        path('drift',[[19.3,8.6],[16.5,2.5,7.35,2.05,4.25,8.38],[1.2,14.4,6.3,21.8,13.6,20.3]],2,false,'0 0 23 12 12');
        path('arrow',[[14.8,8.75],[20.25,9.3],[20.95,3.95]],1.95,false,'0 0 23 12 12');
        dot('pivot',11.92,12,2.3,'0 0 0 12 12 .84 .84');
        dot('step',18.9,16.9,1.85,'0 0 23 12 12');
        board(3,'work-kit');
        path('leaves',[[6.8,3.4],[17.45,3.4]],1.8,false,'0 -.88');
        path('middle',[[4.6,6.85],[19.6,6.85]],1.8,false,'0 -.38');
        path('box',[[5.25,10.14],[18.8,10.14],[20.48,10.14,21.35,11,21.2,12.8],[20.5,18.15],
            [20.32,19.9,19.65,20.54,18,20.54],[6,20.54],[4.35,20.54,3.69,19.9,3.5,18.15],
            [2.8,12.8],[2.65,11,3.52,10.14,5.25,10.14]],1.85,true,'0 .52');
        glint(12,15.16,4.06,'0 .35 11 12 15.16 1.12 1.12',.12);
        board(4,'live-key');
        path('key',[[10.3,4.85],[6.05,4.85],[3.78,4.85,2.75,5.93,2.75,8.28],[2.75,15.9],
            [2.75,18.1,3.92,19.15,6.05,19.15],[17.85,19.15],[20.25,19.15,21.25,18.18,21.25,15.9],[21.25,12.8]],1.86,false,'0 .48');
        path('bolt',[[15.1,2.22],[20.2,2.22],[16.58,7.28],[20,7.28],[11.42,15.4],
             [13.24,9.6],[10.56,9.6]],0,true,'-1 1.2 -4 15 9',.06);
        path('tick',[[6.4,15.25],[8.38,15.25]],1.75,false,'0 .48');
        board(5,'release');
        path('halo',[[19.8,10.7],[20.9,17,15.55,22.15,9.94,20.7],[3.83,19.1,1.63,12.17,5.2,7.4],
            [7.2,4.78,9.98,3.64,13.33,4.32]],1.85,false,'0 0 -14 12 12');
        glint(18.7,5,4.45,'-.1 -.37 24 18.7 5 1.04 1.04');
        path('stem',[[11.84,16.1],[11.84,8.7]],1.88,false,'0 -1',.09);
        path('bloom',[[8.36,12.25],[11.84,8.5],[15.41,12.25]],1.88,false,'0 -1',.09);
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
