// Export the six 64-point boards. Only vector geometry and palette leave the document.
(function(){
    var doc=app.activeDocument,old=app.coordinateSystem,defs='';
    if(doc.name!=='SAITRI-Actions.ai'||doc.artboards.length!==6)throw Error('Open the six-board SAITRI-Actions.ai first.');
    function n(x){return Math.round(x*100)/100;}
    function color(c){
        function channel(x){return ('0'+Math.round(x).toString(16)).slice(-2);}
        if(c.typename==='RGBColor')return '#'+(channel(c.red)+channel(c.green)+channel(c.blue)).toUpperCase();
        if(c.typename!=='GradientColor'||c.gradient.gradientStops.length!==2)throw Error('Use RGB or two RGB gradient stops.');
        var g=c.gradient;
        defs+='    <linearGradient id="'+g.name+'" x1=".25" y1="0" x2=".85" y2="1">'+
            '<stop offset="0" stop-color="'+color(g.gradientStops[0].color)+'"/>'+
            '<stop offset="1" stop-color="'+color(g.gradientStops[1].color)+'"/></linearGradient>\n';
        return 'url(#'+g.name+')';
    }
    function vector(path,board){
        function xy(p){return n(p[0]-board[0])+' '+n(board[1]-p[1]);}
        var pts=path.pathPoints,d='M'+xy(pts[0].anchor);
        if(!path.closed||path.stroked||!path.filled||!/^[a-z-]+$/.test(path.name))throw Error('Use named closed shapes.');
        for(var i=1;i<=pts.length;i++){
            var before=pts[i-1],after=pts[i%pts.length],a=xy(before.rightDirection),b=xy(after.leftDirection);
            if(a!==xy(before.anchor)||b!==xy(after.anchor))d+='C'+a+' '+b+' '+xy(after.anchor);
            else if(i<pts.length)d+='L'+xy(after.anchor);
        }
        return '    <path data-part="'+path.name+'" fill="'+color(path.fillColor)+'" d="'+d+'Z"/>\n';
    }
    try{
        app.coordinateSystem=CoordinateSystem.DOCUMENTCOORDINATESYSTEM;
        var svg='';
        for(var i=0;i<doc.artboards.length;i++){
            var board=doc.artboards[i],id=board.name,layer=doc.layers.getByName(id);
            svg+='  <g id="'+id+'" transform="translate('+i%2*80+' '+Math.floor(i/2)*80+')">\n';
            for(var j=layer.pathItems.length-1;j>=0;j--)svg+=vector(layer.pathItems[j],board.artboardRect);
            svg+='  </g>\n';
        }
        var file=new File(doc.path+'/Actions.svg');
        file.encoding='UTF-8';file.lineFeed='Unix';
        if(!file.open('w'))throw Error(file.error);
        file.write('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 224">\n  <defs>\n'+defs+
            '  </defs>\n'+svg+'</svg>\n');file.close();
    }finally{app.coordinateSystem=old;}
}());
