let timer, visible;
export function stop() {
    clearInterval(timer);
    if (visible) document.removeEventListener("visibilitychange", visible);
}

export function start(page) {
    stop();
    let lastFull = Date.now();
    const refresh = async () => {
        if (document.hidden) return;
        const full = Date.now() - lastFull >= 300000;
        try {
            await page.invokeMethodAsync("RefreshDashboard", full);
            if (full) lastFull = Date.now();
        } catch {
            if (visible === refresh) stop();
        }
    };
    visible = refresh;
    document.addEventListener("visibilitychange", refresh);
    timer = setInterval(refresh, 30000);
}
