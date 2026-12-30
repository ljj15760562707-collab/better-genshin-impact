/** 简中 1080p 短程任务助手。@author liujunjie */
(async function runQuest() {
    "use strict";
    const options = typeof settings === "undefined" ? {} : settings;
    const live = options.execute === true;
    const allowed = String(options.names || "").split(/[,，、\n]/).map(normalize).filter(Boolean);
    const limit = {
        previewMs: 30000, sessionMs: 600000, unknownMs: 8000, talkMs: 240000,
        tickMs: 350, walkMs: 240, nearMs: 100, maxMeters: 80, nearMeters: 5,
        maxStalls: 10, maxTurns: 14, maxRefresh: 2, centerTolerance: 65,
        maxTurn: 110, turnGain: 0.24, stableFrames: 2, maxSegments: 3
    };
    const assets = [];
    let timerActive = false;
    let lastLog = "";

    // 统一消除 OCR 插入的空白和名称外层标点。
    function normalize(value) {
        return String(value || "").replace(/[\s「」『』“”【】]/g, "");
    }

    // 按固定分辨率加载模板，缓存彩色及灰度 Mat，退出时集中释放。
    function template(name, roi, threshold) {
        const mat = file.readImageMatSync("assets/" + name + ".png");
        assets.push(mat);
        if (mat.empty()) throw new Error("模板为空 " + name);
        const ro = RecognitionObject.templateMatch(mat, ...roi);
        assets.push(ro.templateImageGreyMat);
        ro.threshold = threshold;
        ro.maxMatchCount = 2;
        return ro;
    }

    // 仅复制结果值，避免跨帧保存宿主图像对象。
    function scan(frame, ro) {
        const list = frame.findMulti(ro);
        const rows = [];
        for (let i = 0; i < list.count; i++) {
            const item = list[i];
            try {
                rows.push({x: item.x + item.width / 2, y: item.y + item.height / 2,
                    text: normalize(item.text)});
            } finally {
                item.dispose();
            }
        }
        return rows;
    }

    // 只接受可明确解析的对话任务，拒绝战斗、搜索、交付等目标。
    function objective(rows) {
        const text = rows.map(row => row.text).join("");
        const match = text.match(/(?:与|和|找)([\u3400-\u9fff·]{1,12}?)(?:进行)?(?:对话|交谈)/);
        return match && !/击败|提交|交付|调查|寻找线索/.test(text) ? match[1] : "";
    }

    // 距离只能取自目标图标附近，左侧任务栏和其他数字不参与导航。
    function observe(ui) {
        const frame = captureGameRegion();
        try {
            if (frame.width !== 1920 || frame.height !== 1080) throw new Error("仅支持 1920×1080 游戏画面");
            if (scan(frame, ui.talk).length) return {kind: "剧情"};
            if (!scan(frame, ui.main).length) return {kind: "未知界面"};
            const npc = objective(scan(frame, ui.quest));
            if (!npc || (allowed.length && !allowed.includes(npc))) return {kind: "任务未匹配"};
            const prompts = scan(frame, ui.interact);
            if (prompts.length) {
                const y = Math.round(prompts[0].y);
                const lines = scan(frame, RecognitionObject.ocr(1148, y - 21, 340, 42));
                const valid = prompts.length === 1 && lines.length === 1 && lines[0].text === npc;
                return {kind: valid ? "交互" : "交互不匹配", npc};
            }
            const points = scan(frame, ui.point);
            if (!points.length) return {kind: "缺少标记", npc};
            if (points.length > 1) return {kind: "多个标记", npc};
            const {x, y} = points[0];
            const region = RecognitionObject.ocr(Math.round(x) - 70, Math.round(y) - 65, 140, 140);
            const distances = scan(frame, region).map(row => row.text.match(/^(\d{1,4})(?:m|米)$/i)).filter(Boolean);
            if (distances.length !== 1) return {kind: "距离不明", npc};
            const meters = Number(distances[0][1]);
            return {kind: "追踪", npc, meters, offset: Math.round(x - frame.width / 2)};
        } finally {
            frame.dispose();
        }
    }

    // 只在确认进入对话后启用 BetterGI 的自动剧情，禁止额外提交和领取。
    function startTalk() {
        const config = new AutoSkipConfig();
        config.submitGoodsEnabled = false;
        config.autoGetDailyRewardsEnabled = false;
        config.autoReExploreEnabled = false;
        config.closePopupPagedEnabled = false;
        config.quicklySkipConversationsEnabled = options.keepVoice !== true;
        dispatcher.addTrigger(new RealtimeTimer("AutoSkip", config));
        timerActive = true;
    }

    // 本脚本独立运行，不与其他实时任务共享调度器。
    function stopTalk() {
        if (timerActive) {
            dispatcher.clearAllTriggers();
            timerActive = false;
        }
    }

    // 分段按键，取消或异常时同样释放前进键。
    async function walk(meters) {
        try {
            keyDown("W");
            await sleep(meters <= limit.nearMeters ? limit.nearMs : limit.walkMs);
        } finally {
            keyUp("W");
        }
    }

    // 每段对话单独记录进度，禁止在同一目标上反复触发交互。
    function segment() {
        return {npc: "", best: Infinity, stalls: 0, turns: 0, refresh: 0,
            pressed: 0, talking: 0, previous: "", stable: 0, blocked: 0};
    }

    // 对状态及目标做连续帧确认，未知画面不发送移动输入。
    async function loop(ui) {
        const end = Date.now() + (live ? limit.sessionMs : limit.previewMs);
        let state = segment();
        let completed = 0;
        let previousNpc = "";
        while (Date.now() < end) {
            await sleep(limit.tickMs);
            const view = observe(ui);
            const now = Date.now();
            const message = JSON.stringify(view);
            if (message !== lastLog) log.info((live ? "执行 " : "预览 ") + message);
            lastLog = message;
            if (!live) continue;
            const key = view.kind + "/" + (view.npc || "");
            state.stable = key === state.previous ? state.stable + 1 : 1;
            state.previous = key;
            if (state.talking && now - state.talking >= limit.talkMs) return "对话超时";
            if (state.pressed && !state.talking && now - state.pressed >= limit.unknownMs) return "交互后未确认剧情";
            if (!state.blocked) state.blocked = now;
            if (now - state.blocked >= limit.unknownMs) return "画面或目标无法确认，请人工接管";
            if (state.stable < limit.stableFrames) continue;
            if (view.kind === "剧情") {
                if (!state.talking) {
                    if (allowed.length && !state.pressed) return "未通过白名单交互进入剧情，请人工确认";
                    startTalk();
                    state.talking = now;
                }
                state.blocked = 0;
                continue;
            }
            if (view.kind === "未知界面") continue;
            if (state.talking) {
                stopTalk();
                completed++;
                log.info("已返回主界面，对话段数 " + completed);
                if (options.continueNext !== true || completed >= limit.maxSegments) return "本次对话结束";
                previousNpc = state.npc;
                state = segment();
                continue;
            }
            if (state.pressed || !view.npc || view.npc === previousNpc) continue;
            if (state.npc && state.npc !== view.npc) return "目标意外变化";
            state.npc = view.npc;
            if (view.kind === "交互") {
                keyPress("F");
                state.pressed = now;
                state.blocked = 0;
            } else if (view.kind === "缺少标记" && state.refresh < limit.maxRefresh) {
                keyPress("V");
                state.refresh++;
                await sleep(1000);
            } else if (view.kind === "追踪") {
                if (view.meters > limit.maxMeters) return "超出短程范围";
                if (view.meters === 0) continue;
                state.blocked = 0;
                if (Math.abs(view.offset) > limit.centerTolerance) {
                    if (++state.turns > limit.maxTurns) return "视角校准失败";
                    const delta = Math.round(view.offset * limit.turnGain);
                    moveMouseBy(Math.max(-limit.maxTurn, Math.min(limit.maxTurn, delta)), 0);
                    continue;
                }
                if (view.meters < state.best) {
                    state.best = view.meters;
                    state.stalls = 0;
                } else if (++state.stalls >= limit.maxStalls) return "距离未缩短，请人工绕障";
                await walk(view.meters);
            }
        }
        return live ? "达到运行时限" : "预览结束，未发送操作";
    }

    try {
        const ui = {
            main: template("paimon_menu", [0, 0, 220, 160], 0.8),
            talk: template("disabled_ui", [0, 0, 640, 135], 0.8),
            interact: template("F", [1090, 330, 60, 420], 0.82),
            point: template("yellow_track_point_28x", [300, 75, 1320, 915], 0.76),
            quest: RecognitionObject.ocr(0, 220, 650, 235)
        };
        log.info(await loop(ui));
    } catch (error) {
        log.error("任务助手已中止 " + String(error));
        throw error;
    } finally {
        try {
            stopTalk();
        } finally {
            for (const mat of assets.reverse()) if (mat) mat.dispose();
        }
    }
})();
