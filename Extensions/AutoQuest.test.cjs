/** 模拟 BetterGI 宿主，测试实际脚本入口。@author liujunjie */
const test = require("node:test");
const assert = require("node:assert/strict");
const vm = require("node:vm");
const fs = require("node:fs");
const source = fs.readFileSync(__dirname + "/AutoQuest/main.js", "utf8");

// 用虚拟时钟重放每次截图的识别结果，最后一帧持续到退出。
async function simulate(sequence, settings = {execute:true}, cancel = false) {
    let now = 100, index = 0, frames = 0, mats = 0;
    const actions = [], logs = [];
    const mat = () => ({empty:()=>false, dispose:()=>mats++});
    const row = (text="", x=960, y=500) => ({text,x,y,width:0,height:0,dispose(){}});
    const host = {
        settings, Date:{now:()=>now}, log:{info:s=>logs.push(s),error:s=>logs.push(s)},
        file:{readImageMatSync:path=>({...mat(),path})},
        RecognitionObject:{
            templateMatch:m=>({id:m.path.split("/")[1].split(".")[0],templateImageGreyMat:mat()}),
            ocr:(x)=>({id:x===0?"quest":x===1148?"name":"meters"})
        },
        captureGameRegion(){
            const v = sequence[Math.min(index++,sequence.length-1)];
            const data = {
                paimon_menu:v.talk || v.unknown?[]:[row()],
                disabled_ui:v.talk?[row()]:[],
                quest:[row(v.quest || "与琴对话")],
                F:v.name?[row()]:[], name:[row(v.name)],
                yellow_track_point_28x:v.multi?[row(),row()]:v.missing?[]:[row("",v.x)],
                meters:[row(v.meters || "8m")]
            };
            return {width:v.width || 1920,height:1080,dispose(){frames++},
                findMulti(ro){const a=data[ro.id]; a.count=a.length; return a;}};
        },
        keyDown:k=>actions.push("+"+k),keyUp:k=>actions.push("-"+k),
        keyPress:k=>actions.push(k),moveMouseBy:x=>actions.push(x),
        sleep:async ms=>{now+=ms;if(cancel && actions.at(-1)==="+W") throw Error("模拟取消");},
        AutoSkipConfig:class {},RealtimeTimer:class {constructor(name,config){this.name=name;this.config=config;}},
        dispatcher:{addTrigger(t){assert.equal(t.config.submitGoodsEnabled,false);actions.push(t.name);},
            clearAllTriggers(){actions.push("clear");}}
    };
    let error;
    try {await vm.runInNewContext(source,host);} catch(e){error=e;}
    assert.equal(index,frames);
    assert.equal(mats,8);
    if (!cancel && !sequence[0].width && error) throw error;
    return {actions,logs,error};
}

const npc={name:"琴"}, talk={talk:true}, next={quest:"与安柏交谈",name:"安柏"};
test("默认预览无输入",async()=>assert.deepEqual((await simulate([{},npc,npc,talk,talk],{})).actions,[]));
test("转向、前进、对话、清理",async()=>{
    const turn={x:1500};
    const result=await simulate([turn,turn,{},npc,npc,talk,talk,{},{}]);
    assert.deepEqual(result.actions,[110,"+W","-W","F","AutoSkip","clear"]);
});
test("允许连续对话但不重复同名目标",async()=>{
    const result=await simulate([npc,npc,talk,talk,npc,npc,npc,next,next,talk,talk,next,next],{execute:true,continueNext:true});
    assert.deepEqual(result.actions,["F","AutoSkip","clear","F","AutoSkip","clear"]);
});
test("异常时松键",async()=>{
    const r=await simulate([{}],{execute:true},true);
    assert.match(r.error.message,/模拟取消/);
    assert.deepEqual(r.actions,["+W","-W"]);
});
test("错误分辨率中止",async()=>assert.match((await simulate([{width:1600}])).error.message,/1920/));
test("标记消失最多刷新两次",async()=>assert.deepEqual((await simulate([{missing:true}])).actions,["V","V"]));
test("交互后无剧情只按一次",async()=>assert.deepEqual((await simulate([npc])).actions,["F"]));
test("原地卡住停止",async()=>assert.match((await simulate([{}])).logs.at(-1),/距离未缩短/));
test("白名单限制",async()=>assert.deepEqual((await simulate([npc],{execute:true,names:"安柏"})).actions,[]));
test("白名单模式拒绝途中意外剧情",async()=>{
    const result=await simulate([{},{},talk,talk],{execute:true,names:"琴"});
    assert.deepEqual(result.actions,["+W","-W"]);
});
for (const v of [{unknown:true},{multi:true},{meters:"90米"},{meters:"??"},{name:"烹饪"},{quest:"击败敌人"}]){
    test("拒绝不确定操作 "+JSON.stringify(v),async()=>assert.deepEqual((await simulate([v])).actions,[]));
}
