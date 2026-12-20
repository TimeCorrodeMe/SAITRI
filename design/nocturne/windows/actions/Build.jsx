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
    function shine(name,cx,cy,r,ink) {
        draw(name,[[cx,cy-r],[cx+.1*r,cy-.28*r,cx+.26*r,cy-.1*r,cx+.78*r,cy],
            [cx+.26*r,cy+.1*r,cx+.1*r,cy+.28*r,cx,cy+r],
            [cx-.1*r,cy+.28*r,cx-.26*r,cy+.1*r,cx-.78*r,cy],
            [cx-.26*r,cy-.1*r,cx-.1*r,cy-.28*r,cx,cy-r]],ink);
    }
    function flip(points){
        var copy=[];
        for(var i=0;i<points.length;i++){
            var row=[];
            for(var j=0;j<points[i].length;j+=2)row.push(64-points[i][j],points[i][j+1]);
            copy.push(row);
        }
        return copy;
    }
    // Three petals emerge from an opened folded-paper carton. Artwork is
    // built in the full Windows silhouette, without a tile behind the object.
    function bloom(small) {
        var rim=small?'10394C':'123D5B';
        var box=[[8,24],[32,14],[56,24],[54.8,48.6],[54.7,51,53.4,52.5,51,53.7],
                 [35,61.7],[33.2,62.6,30.8,62.6,29,61.7],[13,53.7],[10.6,52.5,9.3,51,9.2,48.6]];
        draw('carton',box,rim);
        draw('left-face',[[10.1,25],[32,34],[32,60.6],[30,59.9],[14,51.8],[11.7,50.6,11.2,50.3,11.1,47.6]],
            small?'27B4A8':glaze('jade-face','77E6C3','0A8F91'));
        draw('right-face',[[53.9,25],[32,34],[32,60.6],[34,59.9],[50,51.8],[52.3,50.6,52.8,50.3,52.9,47.6]],
            small?'197A95':glaze('river-face','28ADAC','194B7D'));
        draw('interior',[[8,24],[32,14],[56,24],[32,36]],rim);
        if(!small) {
            draw('inner-light',[[11,23.9],[32,15.9],[53,23.9],[32,33.4]],glaze('inside','228587','163A5D'));
            draw('base-glint',[[11.3,37],[12.5,48],[12.7,49.5,13.3,50.2,15.4,51.3],[29.5,59.2],[14,51.8],
                [11.9,50.7,11.25,50,11.15,47.7]],'9FF3D9');
            draw('crease',[[31.3,35],[32.6,35],[32.1,60.5],[31.55,60.5]],'86E7D1');
            draw('shadow',[[10.5,32.2],[11,41],[20,46],[22.5,47.2,24.5,46.5,26,44],[32,35.7]],'24838B');
            draw('shadow',[[53.5,32.2],[52.9,41],[44,46],[41.5,47.2,39.5,46.5,38,44],[32,35.7]],'175477');
        }
        if(small)draw('crease',[[30.65,34],[33.45,34],[33.3,59.9],[30.8,59.9]],'8AFFDD');
        var petal=[[32,1],[33.7,5.1,39.1,10.1,39.1,14.2],[39.1,18,34.4,24,32,27.9],
                   [29.6,24,24.9,18,24.9,14.2],[24.9,10.1,30.3,5.1,32,1]];
        var leaf=[[11.7,8.1],[21.2,8.8,28.8,16.8,30.7,29.9],[16,29.2,16.1,16.2,11.7,8.1]];
        draw('bud-border',petal,'155569');
        draw('bud',[[32,4.3],[33.5,7.5,37.5,11,37.5,14.1],[37.5,17.1,33.7,21.9,32,24.8],
            [30.3,21.9,26.5,17.1,26.5,14.1],[26.5,11,30.5,7.5,32,4.3]],
            small?'79FFE4':glaze('bud','EFFFF0','28D0B0'));
        if(!small)draw('bud-glint',[[32,4.4],[31.6,9.7,28.1,12.5,29.4,18.8],[23,11.3,30.6,8,32,4.4]],'FCFFF2');
        var core=[[14.6,10.2],[21.7,11.7,26,17.9,28.6,27.9],[18.2,26.5,18,17,14.6,10.2]];
        var vein=[[19.8,16.2],[25,19.9,26.1,21.8,28.5,27.9],[27.2,27.7],[23.8,20.7,22.3,20,19.8,16.2]];
        for(var side=0;side<2;side++){
            draw('leaf-border',side?flip(leaf):leaf,'135267');
            draw('leaf',side?flip(core):core,small?'67E6BD':glaze(side?'leaf-right':'leaf-left',side?'98F6DB':'AFFAE1',side?'24A78E':'17BA9E'));
            if(!small)draw('vein',side?flip(vein):vein,'E7FFF0');
        }
        var flap=[[8,23],[32,33.5],[32,36.8],[25.6,44],[24.4,45.2,22.9,45.5,21.1,44.6],[2,35.3],
            [.5,34.5,.3,33.4,1.5,31.8]];
        var fold=[[8.8,25.5],[30.6,35],[24.4,42.4],[23.9,43.1,23.2,43.3,21.9,42.7],[2.8,33.5]];
        draw('fold-border',flap,rim);
        draw('fold-border',flip(flap),rim);
        draw('open-left',fold,small?'ABFFDC':glaze('fold-left','E8FFF1','58E2BD'));
        draw('open-right',flip(fold),small?'6AE0CF':glaze('fold-right','A7F5DD','30BFC0'));
        if(!small){
            draw('paper-edge',[[8.8,25.5],[30.6,35],[29.6,36.2],[8.95,27.2],[2.8,33.5]],'F2FFF6');
            draw('paper-edge',[[55.2,25.5],[33.4,35],[34.4,36.2],[55,26.9],[61.2,33.5]],'C4FFF6');
            shine('foil',43.8,48,4.9,'88E5DB');
            shine('foil',48.1,44.6,1.6,'F1FFEF');
            shine('spark',55.65,7.45,4.1,'EEAD49');
            shine('spark',9.6,16.3,2.7,'2BAFA6');
        }
    }
    // Separate vessel silhouette. The lip is curved; the lid and two
    // departing petals follow a rising diagonal.
    function release(small) {
        var edge=small?'9B3747':'89384C';
        draw('vessel',[[8.8,25.5],[56.1,25.5],[52,52.8],[50.2,65,14.4,65,12.8,52.8]],edge);
        draw('rose',[[10.9,27],[54,27],[50,52.4],[48.5,62.2,16.4,62.2,14.9,52.4]],
            small?'F66B57':glaze('dusk','FFB086','DB4360'));
        if(!small){
            draw('shade',[[49,31.4],[54.2,28.2],[50,52.5],[49.6,55.8,43,58.7,34.1,59.45],
                [43.1,56.4,44.8,53.6,45.7,50.3]],'C3425F');
            draw('curved-light',[[13.7,32.2],[17,33.5],[19.3,53.6],[17.4,52.4,16.7,51.9,16.5,49.9]],'FFD2A5');
            draw('base-light',[[18.4,55.4],[24,58,38.7,59.1,48.5,54.8],[44,59.7,25,61.8,18.4,55.4]],'F8867A');
        }
        draw('lip',[[8.8,25.6],[8.8,16.6,56.1,16.6,56.1,25.6],[56.1,35.4,8.8,35.4,8.8,25.6]],edge);
        draw('opening',[[10.8,25.6],[10.8,19.25,54,19.25,54,25.6],[54,32.8,10.8,32.8,10.8,25.6]],
            small?'933857':glaze('inner-dusk','802C49','D0565B'));
        if(!small){
            draw('rim-light',[[10,26],[14.5,32,49.5,32.5,55,26],[54,34.4,12,34.4,10,26]],'FFD5A9');
            draw('cut-light',[[11.2,24.7],[14.1,19.3,45.3,19.7,52.6,23.8],[44,20.9,17.2,20.1,11.2,24.7]],'FFAD86');
        }
        var side=[[20.2,37.8],[27,38.3,30.5,43.6,30.9,48.8],[23.6,48.9,23.7,43.5,20.2,37.8]];
        var middle=[[32,33],[33.2,35,35.7,37.3,35.5,39.3],[35.4,41.4,33.7,43.9,32,46.4],
            [30.3,43.9,28.6,41.4,28.5,39.3],[28.3,37.3,30.8,35,32,33]];
        if(small) {
            draw('petal',[[20,36],[26.6,37.7,29.9,42.4,30.4,50],[22,49,22.7,42.6,20,36]],'FFF4DD');
            draw('petal',[[44.8,36],[38.8,37.7,35.3,42.4,34,50],[42,49.7,42.6,41.8,44.8,36]],'FFF4DD');
        } else {
            draw('petal',side,'FFF2D6',1,.35);
            draw('petal',flip(side),'FFF2D6',1,.35);
            draw('petal',middle,'FFF2D6',1,.35);
            draw('stem',[[32.35,47.9],[34.7,50.45],[32.35,54.4],[30,50.45]],'FFF2D6');
        }
        if(small)draw('rim-light',[[10.3,25.9],[15,31.3,50,31.7,54.5,25.7],[53,35.1,12,35.5,10.3,25.9]],'FFD7AA');
        var angle=-17, offset=1.2;
        function lid(name,points,c){ draw(name,points,c,1,offset,-1,angle); }
        lid('handle',[[22.3,13.4],[23,8.2],[23.4,5.7,24.5,4.8,27.5,4.8],[36.5,4.8],
            [39.5,4.8,40.6,5.7,41,8.2],[41.7,13.4]],edge);
        lid('grip',[[24.6,12.7],[25.1,8.3],[25.3,7.2,26.2,6.9,27.7,6.9],[36.3,6.9],
            [37.8,6.9,38.7,7.2,38.9,8.3],[39.4,12.7]],'FFBA84');
        lid('handle-shadow',[[27.6,12],[28.2,9.5],[35.8,9.5],[36.4,12]],'842D43');
        lid('cover',[[6.1,16.4],[6.1,7.3,57.9,7.3,57.9,16.4],[57.9,19.75],
            [57.9,27.85,6.1,27.85,6.1,19.75]],edge);
        lid('cover-band',[[8.1,16.4],[8.1,9.9,55.9,9.9,55.9,16.4],[55.9,19.4],
            [55.9,24.1,8.1,24.1,8.1,19.4]],small?'FF8B73':glaze('copper','F88D6D','D83F56'));
        lid('cover-light',[[8.15,16.1],[9.1,10,54.9,10,55.85,16.1],[55.85,22.1,8.15,22.1,8.15,16.1]],
            small?'FFD999':glaze('apricot','FFE5AF','FF9361'));
        if(!small) {
            lid('gleam',[[12.2,12.4],[18.3,9.6,28,9.6,39.1,10.1],[30,10.4,20.1,10.9,12.2,12.4]],'FFE1AB');
            lid('enamel',[[8.7,15.8],[12.1,10.7,41.1,10.6,51.9,14.1],[36.9,11.9,14.9,13.1,8.7,15.8]],'FFF5C7');
            lid('edge-light',[[10,18],[16.3,21,35.2,20.2,44.8,19.85],[36.1,21.6,14.8,21.7,10,18]],'FFE1A4');
            draw('drift',[[38,27.8],[39.2,22.9,45,17.1,50.3,17.7],[48.2,24,43.9,27.1,38,27.8]],'A23A4D');
            draw('drift-light',[[39.8,26.5],[41.9,22.3,45.5,19.7,48.6,19.2],[46.7,24.1,43.8,25.4,39.8,26.5]],'FFDB95');
            draw('drift',[[52.6,17.7],[52.9,13,54.8,9.3,58.7,7.8],[58.6,12.8,57,15.6,52.6,17.7]],'E96264');
            shine('spark',57.1,20.2,3.3,'ED9A43');
            shine('spark',10.7,6.9,3.2,'F89569');
        }
    }
    function command(remove) {
        var ink=remove?'6C2D43':'113C44';
        if(remove){
            draw('bin',[[10,28],[9.4,23.3,16,22.5,16.7,27.1],[19.4,47],
                 [19.9,50.3,21.9,51.8,25.6,51.8],[39.2,51.8],[43.5,51.8,44.6,50.2,45.3,46.7],[48.4,26.4],
                 [49.2,22.2,55.8,23.3,55.1,27.6],[51.9,47.8],[51,54.6,47.6,58.6,39.2,58.6],
                 [25.6,58.6],[18.2,58.6,13.5,54.9,12.7,48.3]],ink);
            var petal=[[21.7,29.7],[27.8,30.5,31.4,37.7,30.8,44.7],[23.9,43.9,22,38.1,21.7,29.7]];
            draw('slot',petal,ink);
            draw('slot',flip(petal),ink);
            draw('lid',[[10.5,11.7],[20.7,11.7],[22.1,8.1],[23,5.6,24.7,5,27.4,5],[36.6,5],
                [39.3,5,41,5.6,41.9,8.1],[43.3,11.7],[53.5,11.7],[58.5,11.7,58.5,18.8,53.5,18.8],
                [10.5,18.8],[5.5,18.8,5.5,11.7,10.5,11.7]],ink,1,1.5,1,-6);
            return;
        }
        draw('box',[[10.3,39],[10,34,16.6,33.8,16.9,38.7],[17.4,46.4],[28.6,51.3],[28.6,39.1],
             [28.6,34.5,35.4,34.5,35.4,39.1],[35.4,51.3],[46.6,46.4],[47.1,38.7],
             [47.4,33.8,54,34,53.7,39],[53.1,48.7],[53,50.1,52.4,51.2,50.6,52],[34.3,59.3],
             [32.5,60.1,31.5,60.1,29.7,59.3],[13.4,52],[11.6,51.2,11,50.1,10.9,48.7]],ink);
        var fold=[[9,22.5],[29.5,31.8],[23.3,39.8],[22.2,41.2,21.1,41,19.6,40.4],[3.7,33.1],
                  [2.1,32.3,1.9,30.7,2.8,29.5]];
        draw('fold',fold,ink);
        draw('fold',flip(fold),ink);
        var wing=[[11,9.4],[20.7,10.4,27.7,16.6,28.7,26.7],[19.7,26.1,13.8,19.3,11,9.4]];
        draw('bloom',wing,ink);
        draw('bloom',flip(wing),ink);
        draw('bloom',[[32,1.5],[40,9.6,38.3,14.3,32,22.4],[25.7,14.3,24,9.6,32,1.5]],ink);
    }
    function design(i,id){
        x=i%2*80;y=64-Math.floor(i/2)*80;
        var board=i===0?doc.artboards[0]:doc.artboards.add([x,y,x+64,y-64]);
        board.name=id;
        layer=i===0?doc.layers[0]:doc.layers.add();layer.name=id;
        if(i>=4)command(i%2===1);
        else if(i%2===0)bloom(i===2);
        else release(i===3);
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
