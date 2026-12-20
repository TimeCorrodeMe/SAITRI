// Build editable drawing lessons in Adobe Illustrator from an empty directory.
// Each stack becomes a named native layer. Hidden construction lines remain editable.
(function(){
    var folder=File($.fileName).parent,previous=app.coordinateSystem,doc,group,x=0,y=344;
    function rgb(s){
        var c=new RGBColor();
        c.red=parseInt(s.slice(0,2),16);c.green=parseInt(s.slice(2,4),16);c.blue=parseInt(s.slice(4),16);
        return c;
    }
    function stack(id){
        group=group?doc.layers.add():doc.layers[0];
        group.name=id;
    }
    function paint(p,c,alpha,w){
        p.filled=!w;p.stroked=!!w;p.opacity=alpha===undefined?100:alpha;
        if(w){
            p.strokeColor=rgb(c);p.strokeWidth=w;
            p.strokeCap=StrokeCap.ROUNDENDCAP;p.strokeJoin=StrokeJoin.ROUNDENDJOIN;
        }else p.fillColor=rgb(c);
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
    // Artwork in 720 by 344 pt. Draw the objects for each lesson on
    // separate editable layers so the stage and original stay aligned.
    function shape(c,d,a){var pieces=d.split('M');for(var i=1;i<pieces.length;i++)path(c,'M'+pieces[i],a);}
    function pen(c,w,d,a){var pieces=d.split('M');for(var i=1;i<pieces.length;i++)path(c,'M'+pieces[i],a,w);}
    function N(q){return Math.round(q*100)/100;}
    function ellipse(c,cx,cy,w,h,a,width,angle){
        var r=(angle||0)*Math.PI/180,cos=Math.cos(r),sin=Math.sin(r);
        function xy(dx,dy){return N(cx+dx*w*cos-dy*h*sin)+' '+N(cy+dx*w*sin+dy*h*cos)+' ';}
        var k=.552285;
        path(c,'M'+xy(0,-1)+'C'+xy(k,-1)+xy(1,-k)+xy(1,0)+'C'+xy(1,k)+xy(k,1)+xy(0,1)+
            'C'+xy(-k,1)+xy(-1,k)+xy(-1,0)+'C'+xy(-1,-k)+xy(-k,-1)+xy(0,-1)+'Z',a,width);
    }
    function local(d,x,y,sx,sy,angle){
        var r=(angle||0)*Math.PI/180,cos=Math.cos(r),sin=Math.sin(r);
        return d.replace(/(-?[\d.]+)[ ,](-?[\d.]+)/g,function(pair,h,v){
            return N(x+h*sx*cos-v*sy*sin)+' '+N(y+h*sx*sin+v*sy*cos);
        });
    }
    function shine(c,x,y,s,a){
        shape(c,local('M0 -1Q0.16 -0.15 0.8 0Q0.17 0.15 0 1Q-0.16 0.15 -0.8 0Q-0.17 -0.16 0 -1Z',x,y,s,s,0),a);
    }
    function circle(c,x,y,r,a){ellipse(c,x,y,r,r,a);}
    function paper(c){shape(c,'M0 0L720 0L720 344L0 344Z');}
    var cream='FFF5D8',white='FFFDFC',ink='21334A',blue='435878',moss='235F66',aqua='72B5AE',
        light='BCDCD0',gold='F2BE70',brass='BF8152',rose='E77B79',peach='FFBD9B',wine='91485F';
    function build(key,draw){
        var file=new File(folder.fsName+'/SAITRI-'+key+'.ai');
        if(file.exists)throw Error('A master exists. Choose an empty directory.');
        try{
            app.coordinateSystem=CoordinateSystem.DOCUMENTCOORDINATESYSTEM;
            doc=app.documents.add(DocumentColorSpace.RGB,720,344);
            doc.artboards[0].name=key;
            group=null;
            draw();
            for(var i=0;i<doc.layers.length;i++){
                var l=doc.layers[i];
                if(l.name.substr(0,2)==='01')l.visible=false;
            }
            doc.selection=null;
            var options=new IllustratorSaveOptions();options.pdfCompatible=true;
            doc.saveAs(file,options);
            $.evalFile(new File(folder.fsName+'/Export.jsx'));
            return key+' / '+doc.layers.length+' layers / '+doc.pathItems.length+' paths';
        }finally{
            if(doc)doc.close(SaveOptions.DONOTSAVECHANGES);
            app.coordinateSystem=previous;doc=null;group=null;
        }
    }
    function drawBlossom(){
        stack('00-parchment');
        paper('FCF8EF');
        var leafSpec=[
            [241,248,83,181,29,-23],[249,239,125,105,26,2],[268,224,209,66,28,-35],
            [294,205,287,33,24,21],[346,175,442,33,31,9],[397,155,519,42,22,-14],
            [413,154,585,155,27,-30],[428,151,629,90,24,18],[471,137,638,128,21,21],
            [352,181,514,210,34,36],[319,190,400,284,27,-15],[248,242,85,278,19,30]
        ];
        var flowers=[[507,115,.62,10,5],[223,162,.55,-5,5],[351,130,1,-8,7]];
        var leftTail='M272 228C200 214 189 307 50 239Q72 264 76 286L52 302C162 351 204 249 272 249Z';
        var rightTail='M272 231C341 245 365 320 466 286C540 261 551 206 662 238L619 264L637 304C523 265 523 329 406 329C337 329 305 263 272 246Z';
        var bow='M272 235Q180 265 164 237Q153 222 157 202Q170 183 209 199Q253 217 272 235Z';
        var bow2='M270 234C320 220 353 167 373 197Q399 226 368 249Q342 265 270 244Z';
        var knot='M249 226Q264 215 281 226Q289 237 283 251Q270 264 252 256Q242 241 249 226Z';
        var vein='M164 311C253 242 283 198 366 170C469 135 542 143 613 61M309 194Q338 171 350 132M396 161Q455 154 505 115M262 225Q250 197 224 162M519 126Q540 104 555 65';
        var tip='M0 0C-34 -15 -42 -66 -16 -76Q-6 -81 0 -95Q8 -80 20 -78C41 -72 32 -18 0 0Z';
        function petal(f,i,inner,d){
            var k=f[2]*(inner? .65:1)*(1+.074*Math.cos(i*10+f[1]));
            return local(d,f[0],f[1],k*(inner?1.08:1.2),k*(i==0?1:.96),
                f[3]+(i+(inner? .45:0))*360/f[4]+2*Math.sin(i*4));
        }
        function bloom(fc,layer,ring){
            for(var inner=ring;inner<=ring;inner++)for(var i=0;i<fc[4];i++){
                var stem=petal(fc,i,inner,tip);
                var tint=(i%2==0);
                function P(d){return petal(fc,i,inner,d);}
                if(layer==1){
                    if(inner)continue;
                    pen(blue,1.05,stem,50);
                    pen(blue,.9,P('M0 0Q-9 -53 0 -95M-3 -13Q-11 -46 -20 -54'),46);
                    for(var j=0;j<4;j++)pen(blue,.8,P(local('M0 0L16 -10',-10+j*2,-15-j*4,1,1,0)),34);
                }else if(layer==2){
                    shape('FCF8EF',stem);pen(ink,1.45,stem,87);
                }else if(layer==3){
                    shape(inner?(tint?'FFE9DE':'FFEFDF'):(tint?'FFCDBC':'FFCEBF'),stem);
                    pen('904955',1,stem,53);
                }else if(layer==4){
                    shape(rose,P(inner?'M0 0C-19 -17 -29 -41 -19 -66Q-6 -38 9 -39Q20 -41 23 -63Q34 -22 0 0Z':
                        'M0 0C-9 -9 -33 -28 -29 -63Q-19 -39 -9 -50Q8 -54 24 -74C38 -47 24 -17 0 0Z'),inner?69:65);
                    shape('B63E58',P('M0 0Q-22 -23 -13 -54Q-3 -28 16 -52Q21 -24 0 0Z'),inner?46:33);
                }else if(layer==5){
                    shape(peach,P('M0 0Q-29 -18 -24 -64Q-15 -36 -3 -50Q6 -65 24 -71Q25 -31 0 0Z'),32);
                    shape('FFDDAD',P('M-17 -49Q-12 -64 0 -83Q9 -68 19 -69Q3 -60 -6 -28Q-4 -43 -17 -49Z'),44);
                    pen('FFE8C2',1.0,P('M-9 -29Q-20 -41 -14 -63M-10 -34Q-1 -51 10 -64'),63);
                    if(!inner)shape('EF8278',P('M-4 -58Q-4 -72 1 -89Q5 -75 16 -75Q7 -74 -4 -58Z'),49);
                }else if(layer==7){
                    if(!inner&&i%3!=1)shape(cream,P('M-26 -65Q-21 -75 -15 -76Q-4 -82 0 -95Q-2 -78 -17 -72Z'));
                    if(inner)pen(cream,1.2,P('M8 -70Q1 -62 -3 -46'),91);
                }
            }
            if(layer==5&&ring){
                var x=fc[0],y=fc[1],s=fc[2];
                ellipse(wine,x,y,15*s,14*s);
                for(var j=0;j<18;j++){
                    var a=j*.34+s,r=(18+7*Math.sin(j*8))*s,dx=x+Math.cos(a)*r,dy=y+Math.sin(a)*r;
                    pen('91485F',1, 'M'+x+' '+y+'L'+N(dx)+' '+N(dy));
                    circle(j%2?'FFD379':'FDDCA6',dx,dy,2.4*s);
                }
                circle(gold,x,y,s*8);shine(cream,x,y,s*7);
            }
        }
        function leaves(i,layer){
            var f=leafSpec[i],dx=f[2]-f[0],dy=f[3]-f[1],len=Math.sqrt(dx*dx+dy*dy);
            function curve(u,y){
                return N(f[0]+dx*u-dy*y/len)+' '+N(f[1]+dy*u+dx*y/len);
            }
            function at(t,v){return curve(t,3*t*(1-t)*(f[5]+v*f[4]));}
            function side(v,back){
                var w=f[5]+v*f[4];
                return 'C'+curve(back?2/3:1/3,w)+' '+curve(back?1/3:2/3,w)+' '+curve(back?0:1,0);
            }
            function blade(a,b){return 'M'+at(0,0)+side(a,false)+side(b,true)+'Z';}
            var leaf=blade(-1,1);
            if(layer==1){
                pen(blue,.94,leaf,57);pen(blue,1.2,'M'+at(0,0)+side(0,false),67);
                for(var j=0;j<6;j++){
                    var t=.13+j*.05;
                    pen(blue,.85,'M'+at(t,0)+'L'+at(t+.17,.77),48);
                }
            }else if(layer==2){
                shape('FCF8EF',leaf);pen(ink,1.35,leaf);
                shape(ink,blade(-.065,.03));
            }else if(layer==3){
                shape(['368A81','87B8A7','518E84','7AB2A5'][i%4],leaf);
                shape('1A5562',blade(-.08,1),73);
            }else if(layer==4){
                shape('203B58','M'+at(0,0)+'C'+at(.12,-.37)+' '+at(.38,.1)+' '+at(.78,0)+'Q'+at(.34,.82)+' '+at(0,0)+'Z',63);
            }else if(layer==5){
                shape('FFE998','M'+at(.14,-.4)+'Q'+at(.46,-1.23)+' '+at(.86,-.3)+'Q'+at(.51,-.62)+' '+at(.14,-.4)+'Z',33);
                pen(light,1.16,'M'+at(0,0)+side(-.08,false),78);
                for(var j=0;j<3;j++){
                    var t=.21+j*.14;
                    pen('E8E39C',.97,'M'+at(t,-.08)+'L'+at(t+.17,-.61),66);
                }
            }
        }
        var labels=['','gesture','line','flats','veil','transition','fibers','edge'];
        for(var stage=1;stage<=5;stage++){
            stack('0'+stage+'-'+labels[stage]);
            if(stage==1){
                pen(blue,.85,'M95 293L640 93M164 310Q335 126 614 121M348 35L356 234M241 136L472 123M184 307L537 71',39);
                for(var j=0;j<flowers.length;j++){
                    var f=flowers[j];
                    ellipse(blue,f[0],f[1],87*f[2],84*f[2],45,.9,6);
                    ellipse(blue,f[0]-1,f[1],81*f[2],86*f[2],27,.94,-5);
                    ellipse(blue,f[0],f[1],19*f[2],21*f[2],66,1,0);
                }
                pen(blue,2.4,vein,68);
            }
            if(stage==2){
                shape(ink,'M161 312C253 242 283 198 366 170Q276 208 168 311Z');
                pen(ink,2.2,vein);
                pen(ink,1.1,'M440 148Q560 150 608 176M520 126Q590 113 602 86');
                for(var j=0;j<5;j++)circle(ink,593+j*6,170+(j%2)*5,2+j*.35);
            }
            if(stage==3)pen('41796F',4,vein);
            for(var i=0;i<leafSpec.length;i++)leaves(i,stage);
            if(stage==2)pen(ink,1.7,'M612 61Q611 25 664 33Q653 76 612 61Z');
            if(stage==3){
                shape('FDB09C','M612 61Q611 25 664 33Q653 76 612 61Z');
                shape(moss,'M583 99L608 60L601 43Q612 58 630 53L621 63L632 70Q615 60 604 75Z');
                for(var j=0;j<5;j++)circle(j%2?brass:rose,593+j*6,170+(j%2)*5,2+j*.35);
            }
            if(stage==5)shape(rose,'M614 56Q622 35 655 34Q646 37 640 48Q634 57 614 56Z');
            if(stage==2)pen(ink,1.3,'M546 86L560 59L579 48M552 73L561 45M558 63L545 49');
            if(stage==3){
                for(var j=0;j<4;j++){circle(j%2?gold:rose,[579,561,545,554][j],[48,45,49,63][j],4+j*.75);}
            }
        }
        for(var ring=0;ring<2;ring++)for(var stage=1;stage<=7;stage++){
            if(stage==6||(ring&&stage==1))continue;
            stack('0'+stage+'-'+(ring?'heart':'petals')+'-'+labels[stage]);
            for(var fidx=0;fidx<flowers.length;fidx++)bloom(flowers[fidx],stage,ring);
        }
        for(var stage=1;stage<=7;stage++){
            stack('0'+stage+'-bow-'+labels[stage]);
            if(stage==1||stage==2){
                if(stage==2)shape('FCF8EF',leftTail+rightTail+bow+bow2+knot);
                pen(stage==1?blue:ink,stage==1? .94:1.7,leftTail+rightTail+bow+bow2+knot,stage==1?64:99);
                if(stage==1)pen(blue,.85,'M42 266Q147 342 251 230M277 235Q400 383 540 263L686 246',47);
            }
            if(stage==3){
                shape('395176',leftTail+rightTail);shape('4579A1',bow+bow2);shape('506C8C',knot);
            }
            if(stage==4){
                shape('202B4F','M272 234C199 210 166 328 50 239Q173 293 227 222L272 234Z');
                shape('192949','M273 246C381 329 440 315 495 291C562 258 589 265 637 304C523 265 523 329 406 329C337 329 305 263 273 246Z');
                shape('243451','M271 234Q158 182 164 237Q140 191 183 194Q220 197 271 234ZM277 239Q375 183 375 207Q361 222 277 239Z');
                shape('243451','M264 246Q207 266 169 238L254 230ZM291 236L378 224Q360 279 291 241Z');
                shape('1E3045','M245 227Q275 218 282 226Q263 230 249 250Z');
            }
            if(stage==5){
                shape('739FB8','M55 245C185 306 194 201 254 230C180 224 168 327 55 245Z',78);
                shape('6A92AB','M305 248C361 280 390 345 502 284C547 258 604 226 662 238C558 208 527 283 437 292Q377 302 305 248Z',90);
                shape('93B5C5','M158 212Q162 192 190 197Q175 220 236 225Q194 231 171 220ZM286 231Q359 169 371 195Q373 202 360 211Q351 195 286 231Z',74);
                shape('699FB6','M254 226Q265 219 280 229Q271 239 276 254Q259 265 254 226Z');
            }

            if(stage==6){
                for(var j=0;j<25;j++){
                    var h=j*.68,k=Math.round(12*Math.sin(j*15));
                    pen(j%3?'76B2CA':'A6CAD4',j%2? .54:1.16,'M'+(330+k)+' '+N(266+h)+'Q402 '+N(332+h)+' '+(492+k)+' '+N(277+h),36);
                    pen('99B5C8',.63,'M'+(508+k)+' '+N(270+h)+'Q580 '+N(219+h)+' '+(624+k)+' '+N(238+h),45);
                    pen('C8DFDF',.57,'M'+(76+k)+' '+N(256+h)+'Q134 '+N(286+h)+' '+(186+k)+' '+N(254+h),55);
                }
                pen('B9D7D6',2.3,'M139 276Q158 271 191 257M358 291Q386 308 423 307M500 293Q546 254 586 250',52);
                pen('91B9CB',3.1,'M225 238L209 239M327 220L351 211M415 301L458 296',78);
            }
            if(stage==7){
                pen('E7AD63',2,'M57 246C163 310 208 205 260 239M289 237C400 346 446 315 535 261Q584 225 652 242M90 305Q147 317 191 270M391 322Q434 339 556 288M291 228Q359 180 369 197M178 198Q223 200 250 231');
                shape('FFE6AC','M92 262Q137 273 168 257Q138 280 92 262ZM328 268Q383 314 425 304Q394 323 328 268ZM526 267Q581 228 620 237Q572 237 526 267ZM178 199Q194 189 231 215Q199 200 178 199Z');
                ellipse(gold,267,239,12,15);ellipse(moss,267,239,9,12);ellipse('9DD3C4',264,235,4,5);
                shine(cream,262,234,5);shine(cream,395,306,9);shine(cream,566,245,7);shine(cream,158,262,6);
                pen(brass,.9,'M146 75C265 7 442 10 535 58M142 68C319 -9 524 36 578 89M585 197Q658 155 640 80',51);
                shine(brass,528,51,9);shine(brass,119,143,7);
                shine(gold,171,61,10);shine(gold,556,187,8);shine(cream,497,116,5);
                circle(gold,547,61,3);circle(gold,186,51,2.6);circle(brass,155,83,2.2);
                ellipse(brass,557,188,13,13,59,.65);
            }
        }
    }
    function drawMoonbell(){
        var bg='FCF6E9',lead='344060',lash='392D48',auburn='81455B',dark='192E4B',deep='21455F',
            sky='97CEC9',cyan='78B9B8',pearl='D5EEE0',ice='EBF5DA',warm='FFE4C3',skin='FFE7D7',
            coral='FAAF9D',wine='9C4252',scarlet='D45C66',jade='34858C',shadow='465F77',ribbon='29747D';
        function outline(d,w,c){shape(bg,d);pen(c||lead,w||1.7,d);}
        stack('00-ivory');
        paper(bg);
        stack('01-construction');
        ellipse(blue,358,150,117,113,66,.9);
        ellipse(blue,357,149,114,117,31,1,12);
        ellipse(blue,343,142,129,126,24,.9,-6);
        pen(blue,1.1,'M192 185Q356 145 513 156M193 203Q338 162 541 177M340 20Q302 161 337 279M263 191Q278 237 344 267Q448 241 455 167M222 164L289 239L342 264L411 231L450 167M342 271Q389 236 416 220M254 115L222 42M454 105L502 30M324 249L323 273L161 342M398 249L416 287L601 345M147 329L463 271M354 238L393 344',47);
        pen(blue,1.9,'M289 158Q314 154 331 169M364 165Q389 137 422 146M328 210L336 201M330 224Q347 229 364 217',72);
        ellipse(blue,306,175,18,20,76,1.2);ellipse(blue,390,164,21,23,76,1.2);
        ellipse(blue,306,175,9,12,67,2);ellipse(blue,390,164,11,13,67,2);
        pen(blue,1.1,'M196 108C240 64 293 8 375 33C499 20 499 171 576 152Q553 159 529 143M276 52Q229 107 206 162Q171 209 66 214M122 257C39 315 152 343 227 289Q290 220 206 266M463 253Q582 194 650 252C688 274 559 346 569 299M310 29Q335 65 300 140L285 166M391 35Q387 142 448 141M282 108Q242 109 213 22L235 131M438 96Q490 70 501 12Q522 67 472 120M323 51C319 130 473 160 507 192Q561 218 647 155M266 117C208 169 292 278 235 331',69);
        pen(blue,.8,'M309 49Q319 115 383 129Q355 112 381 68M298 134Q336 143 324 66M305 242L295 301L348 344M422 235L443 282L383 342M307 271Q354 335 426 254M396 301Q485 239 539 307M222 294Q291 257 321 283M204 144Q153 198 95 194Q137 219 188 208M441 120C488 220 602 201 650 158Q570 195 523 157M211 219C183 268 65 266 116 316M496 197C547 288 666 210 617 183M303 150Q274 239 281 294M420 137Q470 199 419 255',63);
        for(var n=0;n<13;n++){
            pen(blue,.9,local('M0 0Q8 -20 42 -45',199+n*4,246-n*2,1,1,0),56);
            pen(blue,.91,local('M0 0L16 -22',323+n*5,262-n,1,1,0),45);
        }
        pen(blue,1.36,'M237 118Q208 102 216 18Q239 89 269 75M432 62Q478 69 495 11Q505 90 460 107M211 303Q270 326 266 225Q261 164 294 101M279 158Q303 145 327 166M366 160Q388 133 418 151M332 222L346 230L364 217M157 342L285 271L348 336Q401 260 448 250L578 341M329 87Q314 47 371 33Q462 33 473 122M192 149Q156 178 95 173M486 93Q501 137 551 154M552 149Q622 190 628 120M445 150Q426 229 483 305',67);
        var mantle='M240 139C222 178 194 181 150 174C99 166 70 205 34 184C75 235 125 188 152 208C172 218 120 224 86 245C17 287 74 341 161 309C139 332 117 336 82 329Q148 361 200 321L251 344L503 344Q523 321 557 317Q611 338 660 308C624 323 572 305 589 292C629 270 704 310 684 245C672 209 613 230 575 214C544 201 600 207 628 176C666 139 630 103 593 115C627 112 637 142 612 150C533 177 505 48 392 45C343 5 241 59 240 139Z';
        stack('02-streamers');
        outline(mantle,1.8);
        pen(lead,1,'M165 293Q138 331 73 303M90 263Q125 229 178 241M54 193Q111 184 139 190M604 163Q623 161 633 136M632 265Q653 275 678 259M474 248Q596 307 631 238');
        stack('04-hair-base');
        shape('58A2A2',mantle);pen(lead,1.65,mantle);
        shape(sky,'M49 192Q105 213 185 185Q240 173 270 129C220 183 154 233 49 192ZM530 147Q618 196 633 131Q645 186 532 182ZM91 245C56 276 71 309 146 296Q55 326 62 277Q65 259 91 245ZM546 228C636 239 694 207 681 271Q682 221 546 228Z');
        stack('05-curl-shadow');
        shape('2C697F','M151 310C58 334 38 276 167 263Q225 252 202 217Q212 166 281 132L443 102Q467 177 535 203Q517 224 594 238Q679 234 650 261Q614 243 593 272Q550 312 583 316Q541 297 507 342L274 344Q213 324 219 299Q132 368 91 333Q163 339 180 281Z');
        shape('95C6B0','M54 188C93 182 147 159 189 186Q119 181 99 199Q75 204 54 188ZM439 71Q482 83 520 126Q588 181 622 144Q592 220 439 71Z',76);
        stack('06-nape');
        shape(deep,'M314 139Q200 177 226 235Q238 270 191 287Q210 343 383 344L519 342Q559 304 545 248Q498 254 529 273Q488 252 453 131Z');
        shape('1A3954','M257 143Q201 242 319 267L283 329L479 321L442 135Z');
        pen('30607B',1.4,'M85 309Q213 271 152 223M547 221Q593 238 617 235M517 323Q555 309 574 258');
        stack('10-breeze');
        pen(jade,1.36,'M170 176C93 169 49 233 19 166M158 170C99 163 65 209 34 179M65 299Q38 269 111 223C221 162 128 162 82 177M165 306Q87 349 53 316M174 316Q125 361 48 318M567 201Q684 168 644 109M512 130C575 188 658 148 617 114M579 145C647 190 663 88 590 110M606 335C684 363 732 224 641 218M631 280Q699 291 675 232M630 285C685 291 690 267 682 254');
        pen(brass,.72,'M66 155C159 16 426 -36 615 153M79 150Q216 -13 437 38M480 48Q575 73 635 164M52 248C59 106 184 60 294 47',55);
        stack('11-back-glint');
        shape(ice,'M49 194Q77 196 101 182Q75 204 49 194ZM69 284Q62 263 99 245Q80 261 69 284ZM528 140Q563 172 597 166Q570 179 528 140ZM568 204Q650 163 636 122Q665 171 568 204ZM641 227Q685 226 682 258Q678 233 641 227Z');
        shine(gold,139,127,11);shine(gold,587,74,13);shine(brass,606,87,5.8);
        shine(brass,94,142,5.7);shine(gold,559,64,5);
        circle(warm,110,124,3.5);circle(gold,168,119,2.1);circle(gold,563,94,2.6);
        var neck='M318 207Q326 269 300 278L257 292L339 344L394 344L482 286C421 283 394 276 395 216Z';
        var coat='M154 344Q213 299 276 284L287 255Q329 276 357 323Q385 263 449 250L456 274Q543 291 589 344Z';
        var lapel='M287 255Q320 272 353 315L353 342L271 288L286 273ZM367 311Q398 259 449 250L453 268L485 277L384 344L360 344Z';
        var fall='M234 344L273 290L290 316L299 308L321 344ZM421 344L440 312L454 324L481 284L510 344Z';
        stack('02-shoulders');
        outline(neck);outline(coat);outline(lapel,1.25);
        pen(lead,1.1,fall+'M342 340L269 295M373 343L487 277M261 294L211 344M475 290L538 344');
        stack('04-jacket');
        shape(skin,neck);pen(auburn,1.2,neck);
        shape('EDF4E1',coat);pen(lead,1.9,coat);
        shape('246371',lapel);shape('5DABB0',fall);pen(lead,1.45,lapel);
        shape('325675','M173 344Q209 307 262 292L229 344ZM499 290Q542 309 579 344L530 344Z');
        stack('05-collar-shadow');
        shape('ECA193','M318 225L395 216L404 271Q348 256 324 294Q316 269 318 225Z');
        shape('B3CECC','M254 343L273 290L216 344ZM455 290L509 344L547 344L505 302L455 274Z');
        shape(dark,'M281 278Q317 312 352 328L352 341L269 288ZM368 334L448 256L484 277L388 342L365 342Z');
        stack('06-stand');
        shape(wine,'M320 238L399 225L399 244L337 276L321 271Z',69);
        shape('133655','M237 306L217 343L157 344L199 318ZM513 295L587 343L534 343Z');
        stack('11-trim');
        pen(gold,2.4,'M292 263Q325 284 353 327M362 326Q390 274 444 256M347 337L276 288M382 341L474 278');
        pen(brass,1.1,'M288 268Q321 287 349 327M366 326Q411 273 445 260M272 294L339 343M397 342L481 280');
        shape(gold,'M354 299L377 323L363 344L343 344L332 326Z');
        shape(dark,'M354 305L372 323L360 344L348 344L337 327Z');
        ellipse('3C9698',354,327,10,15);
        shine(cream,354,325,11);shine(gold,417,292,6);
        var face='M269 132C265 170 269 200 281 217C293 235 323 254 339 262C345 265 351 264 358 261C403 242 427 224 442 179Q456 70 368 62Q289 58 269 132Z';
        var ear='M434 165C447 146 468 139 466 157C465 174 451 206 425 202ZM277 171C255 155 242 149 248 174Q256 204 285 208Z';
        stack('02-jaw');
        outline(ear,1.64,auburn);
        pen(auburn,1.2,'M460 156Q445 157 444 179L433 187M252 170Q260 172 264 187');
        outline(face,2,lash);
        stack('04-complexion');
        shape(coral,ear);pen(auburn,1.2,ear);
        shape(skin,face);
        pen('773D50',1.9,'M269 155C263 218 297 238 339 262C345 265 351 264 358 261Q416 239 434 200');
        stack('05-cheek');
        shape('F4B6AB','M269 126L284 122Q273 171 288 207L280 195Q281 224 321 250C266 223 262 203 269 126Z',64);
        shape('F1A89A','M392 238Q429 208 420 173L415 144L440 143Q456 203 392 238Z',71);
        shape('EEA096','M337 192Q332 202 333 208L342 205ZM338 230Q348 233 356 229Q348 238 338 230Z',60);
        shape('EEA29E','M270 157L317 100Q327 129 360 139L350 123Q392 145 434 152L406 92L327 69L273 111Z',61);
        pen(auburn,1.1,'M459 155Q447 157 443 178L433 188M456 167Q452 185 440 192');
        stack('07-blend');
        for(var j=0;j<10;j++){
            ellipse('FFBD91',283+j*.7,176,13+j*.4,32-j*.7,5,0,-4);
            ellipse('F8AE8B',419-j*.57,177,12+j*.42,25-j*.44,5,0,17);
            ellipse('FFE0BC',343,202,14-j,9-j*.5,7);
        }
        shape('FFEFDC','M299 208Q310 232 337 244Q369 248 392 228Q351 259 333 250Q310 239 299 208Z',64);
        stack('08-blush');
        for(var j=0;j<16;j++){
            ellipse('FF8A80',301,198,30-j,15-j*.64,4.5,0,3);
            ellipse('FF8A80',398,190,35-j,17-j*.61,4.3,0,-8);
            ellipse('F5A797',336,206,14-j*.69,8-j*.39,3.4,0,7);
        }
        stack('09-diffusion');
        for(var j=0;j<9;j++){
            ellipse('FFE6D4',325,196-j*.16,14-j*.82,18-j*.74,5.5,0,19);
            ellipse('FFE1C7',322,230-j*.6,25-j*1.4,16-j*.8,3.8,0,37);
            ellipse('FFEBD0',395-j*.72,207-j*.6,21-j*.7,8,6.9,0,-24);
            ellipse('FFDFC6',380,201-j*.59,15,6,6.3,0,-17);
            ellipse('FFF0DB',341,197-j*.66,10,5,9,0,-15);
        }
        pen('D67878',.72,'M294 199L297 194M300 200L303 194M306 199L308 195M396 192L399 186M402 191L405 185M408 190L411 184',73);
        shape(white,'M335 197Q336 192 340 195L338 199Z');
        ellipse('FFF4E2',401,187,5.3,1.65,95,0,-13);
        ellipse('FFF4E2',297,196,3.8,1.4,95,0,10);
        function eye(left,step){
            var x=left?305:388,y=left?174:164,s=left?-.85:1.09,t=left? .91:1.02,
                theta=left?-.5:-7.4;
            function E(d){return local(d,x,y,s,t,theta);}
            var outlineEye=E('M-24 -2Q-9 -22 13 -15Q20 -14 26 -10L20 6Q16 13 3 15Q-17 17 -24 -2Z');
            var iris=E('M-14 -11C-19 -2 -16 15 -2 15C13 16 18 0 13 -14Q-1 -21 -14 -11Z');
            if(step==3){
                shape(white,outlineEye);pen(lash,1.4,iris);
                shape(lash,E('M-25 1C-19 -20 5 -25 22 -17Q27 -15 33 -23Q34 -15 28 -11Q32 -10 36 -13Q34 -8 28 -7Q27 1 21 7L21 -3Q16 -16 2 -14Q-16 -14 -25 1Z'));
                shape(lash,E('M10 -16Q20 -19 19 -24Q22 -19 19 -16ZM20 -14Q27 -20 25 -26Q30 -22 28 -14ZM22 -4Q32 -2 36 -6Q31 1 23 -1Z'));
                pen(wine,.98,E('M-22 -10Q-7 -26 12 -21M4 15Q17 15 21 8M17 12L20 15M21 9L25 12M22 6L27 7'));
                shape('713F50',E('M-27 -26Q-1 -47 23 -31Q3 -39 -21 -25Z'));
            }else if(step==4){
                shape('479399',iris);
                shape(deep,E('M-16 -10Q-2 -21 14 -13L15 -2Q3 -9 -16 -1Z'));
                shape(lash,E('M-24 -3C-15 -24 14 -21 27 -11L22 -5C12 -18 -12 -16 -24 -3Z'));
            }else if(step==5){
                shape(dark,E('M-15 -9Q-3 -18 14 -12C18 6 9 10 -4 7Q-16 4 -15 -9Z'));
                ellipse(lash,x-1,y-2,6.7*Math.abs(s),10*t,98,0,theta);
                shape('94EDD8',E('M-12 3Q-6 11 1 9Q10 8 12 2Q11 14 0 14Q-10 13 -12 3Z'));
                pen(lash,.86,iris);
            }else if(step==12){
                shape('FFF199',E('M-10 10Q-5 13 -1 12Q8 12 11 6Q9 14 0 14Q-6 14 -10 10Z'));
                for(var j=0;j<7;j++){
                    var a=.23+2.55*j/6;
                    circle(j%2?gold:white,x+Math.cos(a)*Math.abs(s)*11.6,y+Math.sin(a)*t*10.6,j%2?1.23:.7);
                }
                ellipse('FFFFEB',x-8,y-8,4.6,4.9,99,0,-12);
                circle(white,x-.6,y-10,1.5);shine(white,x+7,y+4,3.5);
                shine(white,x-8,y-8,7.3);circle('9DFFFF',x-9,y,1.8);
                circle(white,x+16,y+13,1.3);
            }
        }
        stack('03-expression');
        eye(true,3);eye(false,3);
        pen(auburn,1.18,'M335 197Q334 202 331.8 204L335 205M339 205L342 204M342 237Q346 239 352 236',85);
        shape(wine,'M328 222Q347 229 367 215Q361 231 349 232Q340 232 328 222Z');
        shape('F89488','M338 229Q347 225 357 228Q349 236 338 229Z');
        shape(white,'M333 223Q350 225 364 217L360 223L357 222Q344 228 333 223Z');
        pen(auburn,1.1,'M327 221Q345 230 366 215');
        stack('04-iris');eye(true,4);eye(false,4);
        stack('05-iris-shade');eye(true,5);eye(false,5);
        stack('12-glint');eye(true,12);eye(false,12);
        var leftCurl='M267 79C219 125 202 163 139 163Q183 181 215 154C204 211 99 209 98 262C97 303 198 275 212 299Q216 307 163 333C226 347 276 294 231 272C198 256 174 273 163 256C202 251 227 239 248 220Q277 176 267 79Z';
        var rightCurl='M430 71C496 59 502 139 559 166C545 166 508 158 483 132C489 179 545 198 583 181Q572 205 549 209C567 220 624 220 624 254Q619 280 557 275C513 276 540 323 595 310C567 355 477 326 470 280C464 239 558 257 551 247Q491 229 455 201Z';
        var leftLock='M284 102C258 127 251 172 265 210Q295 279 236 312Q220 323 190 325C246 325 320 293 287 219Q251 175 284 102Z';
        var rightLock='M419 111Q444 152 420 220C407 257 443 313 481 310Q528 306 503 263Q503 292 479 287C441 266 449 245 463 206Q502 127 419 111Z';
        var cap='M227 159C226 74 277 32 316 34Q349 4 397 31C440 29 495 100 471 165Q464 135 448 142Q460 154 458 178C433 170 420 145 417 111Q413 127 424 139Q364 138 334 89C350 121 332 151 315 155Q329 127 312 109Q316 131 292 139Q306 127 298 106Q269 126 268 187Q249 168 255 148Z';
        stack('02-curls');
        outline(leftCurl);outline(rightCurl);
        outline(leftLock,1.63);outline(rightLock,1.7);
        outline(cap,1.92);
        pen(lead,1.05,'M308 57C248 82 237 166 180 194M109 252Q124 238 156 236M156 260Q127 256 108 271M116 272Q134 274 146 265M203 331Q234 326 244 295M243 174Q241 227 268 237M299 48Q243 103 264 163M459 154Q452 111 428 102M427 229Q444 208 432 185M462 293C406 263 450 226 448 169M335 70Q352 99 335 135M357 44Q392 47 417 110M461 87Q493 151 543 159M466 96C490 186 568 158 574 139M477 165Q518 230 558 204M507 257Q580 257 606 244M519 312Q537 319 565 315');
        stack('04-forelock');
        shape('9AD6C9',leftCurl+rightCurl);
        pen(lead,1.75,leftCurl+rightCurl);
        shape('B4E3D6',leftLock+rightLock);pen(lead,1.72,leftLock+rightLock);
        shape(pearl,cap);pen(lead,1.9,cap);
        stack('05-fringe');
        shape('61ABB0','M267 80Q198 208 134 166Q156 186 208 162C175 208 125 199 103 248Q135 218 190 220Q227 220 251 155Q204 187 220 165Z');
        shape('36808A','M103 267C155 245 176 264 211 226C196 262 156 242 165 259Q175 269 216 269Q265 277 244 312Q197 330 176 330Q270 284 138 278Q116 279 103 267Z');
        shape('6AB5AE','M476 110C514 173 529 148 550 164C524 165 495 137 483 128Q491 204 572 187Q513 239 472 180ZM489 214Q587 202 619 249Q585 219 518 231Z');
        shape('37808D','M474 260C513 268 635 275 621 242Q639 279 555 274Q513 277 546 303Q550 320 587 315C564 339 489 318 502 280Q468 290 474 260Z');
        shape('76B3B3','M259 143Q248 196 277 225Q303 289 243 309Q291 281 271 228Q245 183 259 143ZM439 143Q447 171 433 219C412 264 449 315 488 310Q443 290 442 247C442 212 475 179 463 147L460 171Z');
        shape('A0D2C6','M249 138Q254 97 294 64Q247 129 268 178L250 146L228 159ZM299 103C299 66 307 56 326 46C317 67 307 86 313 114Q303 135 298 135Q308 115 299 103ZM325 74Q348 123 318 153Q363 143 335 88Q384 152 422 138Q367 116 325 74Z');
        shape('79B7B1','M351 57Q399 94 414 125L407 98Q425 142 456 172Q435 157 445 114Q454 146 471 160Q478 130 458 94C449 63 386 29 372 35Q397 42 409 66L379 52L382 70Z');
        stack('06-curl-depth');
        shape('2F677D','M244 274Q249 302 228 322Q200 339 164 334Q210 320 244 274ZM248 206Q209 256 158 256C185 240 229 201 230 179L246 159Z');
        shape('265574','M564 272Q495 275 546 312Q502 310 497 278Q469 277 472 257Q498 271 564 272ZM444 240Q455 296 501 288Q497 316 474 299Q446 286 444 240ZM529 228Q510 225 475 205Q492 208 502 205Z');
        shape('438787','M317 154Q329 139 319 113L323 120L323 109C341 126 330 145 317 154ZM406 104Q431 144 436 126L457 174Q416 142 421 119L425 137Z');
        pen('2B4A5D',1.37,leftCurl+rightCurl);
        pen('30495B',1.33,leftLock+rightLock);
        pen(lead,1.52,cap);
        stack('10-frays');
        pen(lead,.9,'M298 41Q248 41 219 128Q193 170 130 159M267 57Q221 70 201 133Q168 171 104 153M242 145C253 246 103 182 87 260C90 292 189 274 212 307M99 282Q189 277 209 301M101 255Q139 237 187 241M212 221Q170 260 133 252M258 134Q231 239 296 249M247 171Q232 235 295 254M277 199Q312 313 211 327M276 224Q307 258 286 291M251 265Q295 292 244 322M288 99Q253 123 249 185M347 67Q336 122 401 137M357 66Q352 112 392 131M362 54Q388 48 423 126M324 55Q298 99 330 137M322 60Q302 105 325 132');
        pen(lead,1,'M432 47C491 65 496 141 576 170M449 68Q494 151 560 168M491 179C550 248 609 188 638 261Q626 280 587 280M482 186Q535 249 613 231M447 164Q426 215 437 265M460 186Q466 234 429 236M419 208Q399 282 490 320Q542 302 504 265M431 195C402 247 396 299 473 333M533 250Q488 290 536 322M558 254Q487 273 555 329M507 244Q573 257 613 240');
        pen(jade,1.1,'M281 97Q242 160 197 175M260 87Q208 178 146 168M296 48Q254 99 264 154M306 40Q282 71 270 118M307 83Q339 141 325 142M364 53Q378 88 416 102M392 43Q453 56 458 145M238 272Q224 288 224 308M286 112Q245 141 264 186M472 191Q496 229 558 233Q655 251 556 268');
        stack('11-luster');
        shape('FFFFE8','M235 121Q250 75 287 59L272 78L284 76Q258 97 245 124L246 112ZM281 94Q290 75 311 71L305 84L299 83Q285 102 282 101ZM315 68Q340 42 357 51L355 65L334 69L333 64L325 72ZM354 64Q374 49 407 65L399 77L387 67L387 74L374 69L369 72ZM448 112Q463 121 461 140Z');
        shape(ice,'M179 197Q218 184 232 138Q228 175 218 186L214 179Q197 196 179 197ZM103 252Q138 220 180 225L166 240L158 232Q139 234 103 252ZM250 215Q290 256 264 290Q278 254 262 248L263 242ZM477 157Q506 217 559 194L538 205Q506 209 477 157ZM514 224Q584 206 612 236Q583 226 564 232L553 226Q531 232 514 224ZM524 301Q556 322 581 314Q538 330 524 301ZM436 216Q422 244 450 281Q425 266 428 246L432 252Z');
        pen(white,1.2,'M275 100Q293 50 320 46M340 45Q383 11 423 84M118 236Q148 212 196 215M481 149Q504 195 538 192M449 195Q468 193 459 165M492 267Q555 263 586 246M166 254Q201 274 230 262');
        shine(cream,312,71,6);shine(cream,190,210,5);shine(cream,527,222,5);
        var horns='M272 81C254 73 229 54 217 15C207 68 218 111 248 126Q268 115 272 81ZM429 66Q481 67 494 8C510 47 499 94 458 107Q439 104 429 66Z';
        var cuffs='M238 118Q266 111 267 78L276 82Q273 119 245 127ZM430 63L440 62Q450 96 468 100L458 108Q439 103 430 63Z';
        stack('02-horns');
        outline(horns,2.15);outline(cuffs,1.3);
        pen(lead,1.35,'M218 71Q230 73 245 61M224 95Q245 93 256 73M470 55Q481 65 499 60M455 60Q472 86 491 79');
        stack('04-horn-color');
        shape(deep,horns);pen(lash,2,horns);
        shape('497684','M218 21Q227 82 259 87Q240 106 226 86Q216 68 218 21ZM494 13Q486 88 452 89Q450 83 440 69Q475 67 494 13Z');
        shape(gold,cuffs);pen(brass,1.2,cuffs);
        stack('05-horn-shade');
        shape('102542','M217 25Q219 96 249 99L239 116Q208 88 217 25ZM458 94Q498 76 495 17Q513 66 470 98Z');
        pen(dark,2.15,'M218 53Q223 54 233 51M218 71Q234 74 245 61M225 92Q247 95 256 73M474 50Q481 60 499 54M461 59Q474 83 491 77M484 39Q489 44 498 41');
        stack('06-horn-base');
        shape('11243D','M245 128Q273 115 277 82Q279 130 248 138ZM430 65Q442 101 460 109L449 117Q429 105 430 65Z');
        stack('11-horn-gold');
        pen(gold,1.36,'M224 92Q246 94 256 73M460 58Q476 85 493 76M220 72Q230 75 245 62M474 51Q481 63 498 56');
        shape(cream,'M217 16Q228 48 246 65Q221 49 217 16ZM494 9Q491 42 476 51Q490 32 494 9ZM240 120Q263 113 271 91Q269 115 240 120ZM436 65Q444 87 456 96Q439 89 436 65Z');
        shine(cream,228,93,4.7);shine(gold,482,77,5);
        var clip='M431 109C435 87 463 86 471 104C460 99 447 106 446 117C446 126 454 132 464 130C449 146 423 130 431 109Z';
        var twigs='M452 116Q476 80 496 93Q478 124 452 116ZM456 120Q494 108 504 128Q473 139 456 120ZM450 120Q436 125 424 116Q412 108 411 92Q441 96 450 120Z';
        stack('02-pin');
        outline(clip,1);outline(twigs,1);
        pen(lead,1.26,'M448 124Q489 156 519 136M457 128Q478 163 513 154M502 153L502 206');
        stack('04-gems');
        shape('EEC068',clip);pen(brass,1.12,clip);
        shape('236273',twigs);pen('D3984C',1.3,twigs);
        pen('A56C3C',1.9,'M448 124Q489 156 519 136M457 128Q478 163 513 154M502 153L502 206');
        shape(gold,'M452 100L468 118L451 139L437 118ZM502 187L511 205L501 223L494 205Z');
        shape('325775','M452 105L464 119L451 134L440 118ZM502 192L507 206L501 218L497 205Z');
        circle('217581',452,119,8);circle(gold,502,161,4);
        stack('05-metal');
        shape(brass,'M430 112Q440 138 464 130Q438 149 430 112Z');
        shape('1E3A56','M441 118L452 129L464 118L452 133Z');
        pen(warm,1.18,'M450 118L491 95M456 120L500 127M415 96L452 119');
        stack('11-jewels');
        pen(gold,1.05,'M451 123Q494 158 521 135M463 136Q488 164 513 154M502 153L502 206M253 116Q218 146 189 129');
        shape(cream,'M434 105Q440 88 466 100Q445 96 434 105ZM491 95Q484 103 467 106Q486 98 491 95Z');
        shine(white,452,118,9);shine(cream,480,99,5.7);shine(cream,498,125,4.7);shine(cream,502,203,5.5);
        for(var j=0;j<11;j++){
            var t=j*.1,u=1-t;circle(cream,448*u*u+978*t*u+519*t*t,124*u*u+312*t*u+136*t*t,1.18);
        }
        circle(cream,502,162,2.2);circle(gold,502,177,1.95);
        circle(gold,206,134,3.15);circle(cream,205,133,1.35);
        pen(brass,1.06,'M206 136L206 177');shine(gold,206,181,9);shine(white,206,181,4.6);
        shine(cream,270,95,5);
    }
    if(File(folder.fsName+'/SAITRI-Blossom.ai').exists||File(folder.fsName+'/SAITRI-Moonbell.ai').exists)
        throw Error('An illustration already exists. Choose a fresh directory.');
    return build('Blossom',drawBlossom)+' | '+build('Moonbell',drawMoonbell);
}());
