// Export editable Illustrator paths, including their native motion notes.
(function(){
    var doc=app.activeDocument, old=app.coordinateSystem;
    function n(x){return String(Math.round(x*100)/100);}
    function convert(p,b){
        var pts=p.pathPoints, count=pts.length, info=p.note.split('|');
        function xy(pair){return n(pair[0]-b[0])+' '+n(b[1]-pair[1]);}
        var d='M'+xy(pts[0].anchor);
        for(var k=1;k<count+(p.closed?1:0);k++){
            var left=pts[k-1],right=pts[k%count],a=xy(left.rightDirection),z=xy(right.leftDirection);
            if(a!==xy(left.anchor)||z!==xy(right.anchor))d+='C'+a+' '+z+' '+xy(right.anchor);
            else if(k<count)d+='L'+xy(right.anchor);
        }
        var out='    <path d="'+d+(p.closed?'Z':'')+'" ';
        out+=p.stroked?'fill="none" stroke="currentColor" stroke-width="'+n(p.strokeWidth)+'" stroke-linecap="round" stroke-linejoin="round"':'fill="currentColor"';
        var keys=['move','delay','alpha'];
        for(k=0;k<3;k++)if(info[k])out+=' data-'+keys[k]+'="'+info[k]+'"';
        return out+'/>\n';
    }
    try{
        app.coordinateSystem=CoordinateSystem.DOCUMENTCOORDINATESYSTEM;
        var svg='<svg xmlns="http://www.w3.org/2000/svg">\n';
        for(var i=0;i<doc.artboards.length;i++){
            var board=doc.artboards[i], layer=doc.layers.getByName(board.name);
            svg+='  <symbol id="'+board.name+'" viewBox="0 0 24 24">\n';
            for(var j=layer.pathItems.length-1;j>=0;j--)svg+=convert(layer.pathItems[j],board.artboardRect);
            svg+='  </symbol>\n';
        }
        var sheet='Workspace';
        if(doc.name==='SAITRI-Orbit.ai')sheet='Orbit';
        if(doc.name==='SAITRI-Pen.ai')sheet='Pen';
        if(doc.name==='SAITRI-Stroke.ai')sheet='Stroke';
        var out=new File(doc.path+'/'+sheet+'.svg');
        out.encoding='UTF-8';out.lineFeed='Unix';
        if(!out.open('w'))throw Error(out.error);
        out.write(svg+'</svg>\n');out.close();
    }finally{app.coordinateSystem=old;}
}());
