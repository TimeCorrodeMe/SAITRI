// Export nine purpose illustrations from the editable Illustrator artboards.
(function () {
    var doc=app.activeDocument, previous=app.coordinateSystem;
    if(doc.name!="SAITRI-Studies.ai")throw Error("Open SAITRI-Studies.ai first.");
    function round(x){return Math.round(x*100)/100;}
    function hex(c){
        function pair(n){return ("0"+Math.round(n).toString(16)).slice(-2);}
        return "#"+(pair(c.red)+pair(c.green)+pair(c.blue)).toUpperCase();
    }
    function vector(path,board){
        function xy(pt){return round(pt[0]-board[0])+" "+round(board[1]-pt[1]);}
        var points=path.pathPoints,d="M"+xy(points[0].anchor);
        for(var i=1;i<points.length+(path.closed?1:0);i++){
            var before=points[i-1],after=points[i%points.length];
            var a=xy(before.rightDirection),b=xy(after.leftDirection);
            if(a!=xy(before.anchor)||b!=xy(after.anchor))d+="C"+a+" "+b+" "+xy(after.anchor);
            else if(i<points.length)d+="L"+xy(after.anchor);
        }
        var attrs='fill="'+(path.filled?hex(path.fillColor):"none")+'"';
        if(path.stroked)attrs+=' stroke="'+hex(path.strokeColor)+'" stroke-width="'+round(path.strokeWidth)+'"';
        return '      <path '+attrs+' opacity="'+round(path.opacity/100)+'" d="'+d+(path.closed?"Z":"")+'"/>\n';
    }
    try{
        app.coordinateSystem=CoordinateSystem.DOCUMENTCOORDINATESYSTEM;
        var svg='<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 320 320" stroke-linejoin="round" stroke-linecap="round">\n';
        for(var i=0;i<9;i++){
            var id=doc.artboards[i].name, layer=doc.layers.getByName(id), board=doc.artboards[i].artboardRect;
            svg+='  <g id="'+id+'" transform="translate('+(i%3*112)+' '+(Math.floor(i/3)*112)+')">\n';
            for(var j=layer.groupItems.length-1;j>=0;j--){
                var group=layer.groupItems[j], paths=group.pathItems;
                svg+='    <g id="'+id+'-'+group.name+'">\n';
                for(var k=paths.length-1;k>=0;k--)svg+=vector(paths[k],board);
                svg+='    </g>\n';
            }
            svg+='  </g>\n';
        }
        var file=new File(doc.path+"/StudyMarks.svg");
        file.encoding="UTF-8";file.lineFeed="Unix";
        if(!file.open("w"))throw Error(file.error);
        file.write(svg+"</svg>\n");file.close();
    }finally{app.coordinateSystem=previous;}
}());
