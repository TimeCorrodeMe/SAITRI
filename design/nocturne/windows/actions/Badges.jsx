// Adobe Illustrator. Run a copy next to Export.jsx in a fresh directory.
// The six boards separate the two Windows optical sizes and the moving button parts.
(function(){
    var home=File($.fileName).parent, file=new File(home.fsName+'/SAITRI-Actions.ai');
    if(file.exists)throw Error('Choose an empty directory.');
    var old=app.coordinateSystem,doc,layer,x,y;
    function rgb(s){
        var c=new RGBColor();
        c.red=parseInt(s.substr(0,2),16);c.green=parseInt(s.substr(2,2),16);c.blue=parseInt(s.substr(4,2),16);
        return c;
    }
    function glaze(name,a,b){
        var g=doc.gradients.add();g.name=name;g.type=GradientType.LINEAR;
        g.gradientStops[0].color=rgb(a);g.gradientStops[0].rampPoint=0;
        g.gradientStops[1].color=rgb(b);g.gradientStops[1].rampPoint=100;
        var c=new GradientColor();c.gradient=g;c.origin=[x+16,y-4];c.length=61;c.angle=-57;
        return c;
    }
    // A point is either an anchor or two Bezier handles and an anchor.
    // Closing a smooth path with the first anchor never adds a zero-length segment.
    function draw(name,coords,color,k,dx,dy,angle){
        var p=layer.pathItems.add(),points=[],i,stop=coords.length;
        k=k||1;dx=dx||0;dy=dy||0;angle=(angle||0)*Math.PI/180;
        function pt(a,j){
            var u=(a[j]-32)*k,v=(a[j+1]-32)*k;
            return [x+32+dx+u*Math.cos(angle)-v*Math.sin(angle),y-32-dy-u*Math.sin(angle)-v*Math.cos(angle)];
        }
        var last=coords[stop-1];
        if(last.length===6&&coords[0][0]===last[4]&&coords[0][1]===last[5])stop--;
        for(i=0;i<stop;i++)points.push(pt(coords[i],coords[i].length-2));
        p.setEntirePath(points);p.closed=true;p.name=name;
        for(i=1;i<coords.length;i++)if(coords[i].length===6){
            p.pathPoints[i-1].rightDirection=pt(coords[i],0);
            p.pathPoints[i%stop].leftDirection=pt(coords[i],2);
        }
        p.filled=true;p.stroked=false;p.fillColor=typeof color==='string'?rgb(color):color;
        return p;
    }
    function shell(id,remove,small){
        var leaf=[[37,0],[45,0],[58,0,64,6,64,19],[64,27],[64,53,53,64,27,64],[19,64],
            [6,64,0,58,0,45],[0,37],[0,12,12,0,37,0]];
        draw('rim',leaf,'101D30');
        if(small){draw('enamel',leaf,remove?'FFAA9B':'8CE4D4',.88);return;}
        draw('edge',leaf,remove?'CB6865':'3A988F',.913);
        draw('enamel',leaf,glaze(id+'-glaze',remove?'FFE0CE':'C5F9E8',remove?'FF908B':'69D3C5'),.896,0,-.61);
        draw('light',[[5.3,39],[4.5,16.6,14,3.2,37.4,3.2],[44.3,3.2],
            [54.2,3.2,60.4,8.1,60.4,17.8],[58.4,9.3,52.6,5.4,43.1,5.4],[37.4,5.4],
            [15.8,5.4,7.6,15.8,5.3,39]],remove?'FFF0DF':'EEFFF6');
    }
    function deposit(ink,small,button){
        if(small){
            draw('arrow',[[26,12],[38,12],[38,31],[46,23],[54,31],[32,53],[10,31],[18,23],[26,31]],ink);
            return;
        }
        var k=button?1.22:1;
        draw('tray',[[12,40],[12,35.4,18.2,35.4,18.2,40],[18.2,43.4],
            [18.2,46.1,19.9,47.6,22.5,47.6],[41.5,47.6],[44.1,47.6,45.8,46.1,45.8,43.4],
            [45.8,40],[45.8,35.4,52,35.4,52,40],[52,43.6],[52,50.1,48,53.7,41.5,53.7],
            [22.5,53.7],[16,53.7,12,50.1,12,43.6]],ink,k,0,button?-.6:0);
        draw('arrow',[[28.65,14],[28.65,9.5,35.35,9.5,35.35,14],[35.35,30.35],[42.15,23.55],
            [45.35,20.35,49.9,24.9,46.7,28.1],[34.43,40.37],[33,41.8,31,41.8,29.57,40.37],
            [17.3,28.1],[14.1,24.9,18.65,20.35,21.85,23.55],[28.65,30.35]],ink,k,0,button?-.6:0);
    }
    function lift(ink,small,button){
        if(small){
            draw('bin',[[14,26],[50,26],[47,52],[17,52]],ink);
            draw('lid',[[10,14],[24,14],[24,9],[40,9],[40,14],[54,14],[54,22],[10,22]],ink);
            return;
        }
        var k=button?1.2:1;
        draw('bin',[[15,27],[14.7,23,20.7,22.5,21,26.5],[22.85,44.4],[23.1,46.9,24.2,48,27.1,48],
            [36.9,48],[39.8,48,40.9,46.9,41.15,44.4],[43,26.5],[43.3,22.5,49.3,23,49,27],
            [47.2,44.8],[46.6,51,43.1,54,37,54],[27,54],[20.9,54,17.4,51,16.8,44.8]],ink,k);
        for(var i=-1;i<=1;i+=2)
            draw('slot',[[29.5,28],[29.5,24.5,34.5,24.5,34.5,28],[34.5,40.3],[34.5,43.8,29.5,43.8,29.5,40.3]],
                ink,k,4.62*i*k);
        draw('lid',[[14.3,15.5],[22.2,15.5],[23.2,12.7],[23.9,10.6,25.2,9.9,27.2,9.9],[36.8,9.9],
            [38.8,9.9,40.1,10.6,40.8,12.7],[41.8,15.5],[49.7,15.5],[53.9,15.5,53.9,21.4,49.7,21.4],
            [14.3,21.4],[10.1,21.4,10.1,15.5,14.3,15.5]],ink,k,button?0:1.5,button?0:-1,button?0:-6);
    }
    function design(i,id){
        x=i%2*80;y=64-Math.floor(i/2)*80;
        var small=i===2||i===3,button=i>=4,remove=i%2===1;
        var board=i===0?doc.artboards[0]:doc.artboards.add([x,y,x+64,y-64]);
        board.name=id;
        layer=i===0?doc.layers[0]:doc.layers.add();layer.name=id;
        if(!button)shell(id,remove,small);
        var ink=remove?'4E2331':'113741';
        if(remove)lift(ink,small,button);else deposit(ink,small,button);
    }
    try{
        app.coordinateSystem=CoordinateSystem.DOCUMENTCOORDINATESYSTEM;
        doc=app.documents.add(DocumentColorSpace.RGB,64,64);
        var names=['setup','remove','setup-small','remove-small','setup-button','remove-button'];
        for(var i=0;i<names.length;i++)design(i,names[i]);
        doc.artboards.setActiveArtboardIndex(0);doc.selection=null;
        var options=new IllustratorSaveOptions();options.pdfCompatible=true;
        doc.saveAs(file,options);
        $.evalFile(new File(home.fsName+'/Export.jsx'));
        return 'Illustrator '+app.version+' | '+doc.artboards.length+' artboards | '+doc.pathItems.length+' native paths';
    }finally{
        if(doc)doc.close(SaveOptions.DONOTSAVECHANGES);
        app.coordinateSystem=old;
    }
}());
