// Optional bridge regression: node tests/photoshop/StrokeBridge.js
// The embedded ExtendScript runs against a minimal in-memory Photoshop model.
// It never starts a drawing program or loads user files.
"use strict";
const fs = require("node:fs");
const assert = require("node:assert/strict");
const path = require("node:path");
const vm = require("node:vm");
const jsx = fs.readFileSync(path.join(__dirname, "../../src/SAITRI/Photoshop.jsx"), "utf8");
const ink = "pencilTool", eraser = "eraserTool", brush = "paintbrushTool";
let checks = 0;
function check(value, message) { assert.ok(value, message); checks++; }

function fixture() {
    const settings = {
        [ink]: "ink\u0000|%压力:ø\\\t\r\n",
        [eraser]: "eraser 41px",
        [brush]: "13px hard round"
    };
    const app = {
        documents: [{}], activeDocument: {id: 17},
        foregroundColor: {rgb: {hexValue: "876543"}}, backgroundColor: {rgb: {hexValue: "102030"}},
        currentTool: ink, displayDialogs: "all"
    };
    class ActionReference {
        putClass(c) {this.kind=c;}
        putName(c,name) {this.name=name;}
        putIndex(c,i) {this.index=i;}
        putProperty(c,id) {this.id=id;}
        putEnumerated() {}
    }
    class ActionDescriptor {
        constructor(str) {this.str=str;}
        toStream() {return this.str;}
        fromStream(data) {this.str=data;}
        isEqual(d) {return this.str===d.str;}
        putReference(key,ref) {this.ref=ref;}
        putObject(key,kind,value) {this.value=value;}
        getObjectValue(key) {
            if(key==="currentToolOptions")return new ActionDescriptor(settings[app.currentTool]);
            return this;
        }
        getList() {return this;}
        getString(key) {return typeof key==="number"?"试笔 / 练习":"";}
        get count() {return 1;}
    }
    let writes=0;
    function executeAction(op,d) {
        if(op==="set"){
            writes++;
            settings[d.ref.kind]=d.value.str;
        } else if(op==="select"){
            settings[app.currentTool]="13px soft \u0000%|新";
            app.foregroundColor={rgb:{hexValue:"FF1100"}};
        } else throw Error("unexpected operation");
    }
    const run=vm.runInNewContext(jsx,{
        stringIDToTypeID: str=>str, app, ActionReference, ActionDescriptor,
        executeActionGet: ()=>new ActionDescriptor(), executeAction, DialogModes: {NO:"no"}
    });
    const job={op:"borrow",nativeEraser:false,tool:brush,index:1,panel:0,
        name:"试笔 / 练习",signature:run({op:"read"}).split("\n")[0].split("|")[1]};
    return {run,app,job,settings,writes:()=>writes};
}

for(const tool of [ink,brush]){
    for(const nativeEraser of [true,false]){
        const x=fixture();x.app.currentTool=tool;
        const before=x.settings[tool];
        const response=x.run({...x.job,nativeEraser});
        check(response.startsWith("LOAN|"),"captured source before selecting");
        check(x.app.currentTool===(nativeEraser?eraser:brush),"temporary selection");
        check(x.app.displayDialogs==="all"&&x.app.foregroundColor.rgb.hexValue==="876543","restore dialogs and color");
        const back={op:"return",state:response.slice(5)};
        check(x.run(back)==="RESTORED","return after stroke");
        check(x.app.currentTool===tool&&x.settings[tool]===before,"restore descriptor bytes including separators");
        check(x.run(back)==="CHANGED","old state cannot undo the next selection");
    }
}
for(const change of ["document","closed","tool","settings","preset"]){
    const x=fixture();x.app.currentTool=brush;
    const response=x.run(x.job);
    if(change==="document")x.app.activeDocument.id++;
    if(change==="closed")x.app.documents=[];
    if(change==="tool")x.app.currentTool="zoomTool";
    if(change==="settings")x.settings[brush]+=" 62px";
    if(change==="preset")x.settings[brush]="another preset";
    const state=JSON.stringify([x.app,x.settings]);
    check(x.run({op:"return",state:response.slice(5)})==="CHANGED",change+" cancels");
    check(x.writes()===0&&JSON.stringify([x.app,x.settings])===state,"no edits after "+change);
}
{
    const x=fixture();x.app.currentTool=brush;
    const original=x.settings[brush];
    check(x.run({...x.job,signature:"stale"}).startsWith("STOP|"),"refreshed panel required");
    check(x.run({...x.job,tool:"eraserTool"}).startsWith("ERROR|"),"mismatched target fails");
    check(x.app.currentTool===brush&&x.settings[brush]===original&&x.app.displayDialogs==="all","failed selection rolls back");
    x.app.currentTool=eraser;
    check(x.run({...x.job,nativeEraser:true}).startsWith("ERROR|"),"already using the eraser");
    x.app.currentTool="horizontalTypeTool";
    check(x.run(x.job).startsWith("ERROR|"),"type tool protection");
    x.app.documents=[];
    check(x.run({...x.job,nativeEraser:true}).startsWith("ERROR|"),"no open document");
}
console.log("PASS Photoshop borrow bridge "+checks+" simulated checks");
