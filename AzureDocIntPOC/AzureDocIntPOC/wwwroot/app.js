// ── File download ──────────────────────────────────────────────────
window.downloadFile = (filename, mimeType, content) => {
    const blob = new Blob([content], { type: mimeType });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    URL.revokeObjectURL(url);
};

// ── Camera capture ─────────────────────────────────────────────────
window.triggerCameraCapture = (dotNetRef) => {
    const input = document.createElement('input');
    input.type = 'file';
    input.accept = 'image/*';
    input.capture = 'environment';
    input.onchange = async (e) => {
        const file = e.target.files[0];
        if (!file) return;
        const arrayBuffer = await file.arrayBuffer();
        const bytes = Array.from(new Uint8Array(arrayBuffer));
        await dotNetRef.invokeMethodAsync('OnCameraCapture', bytes, file.name, file.type);
    };
    input.click();
};

// ── Mobile detection ───────────────────────────────────────────────
window.isMobileDevice = () => {
    return /Mobi|Android|iPhone|iPad|iPod/i.test(navigator.userAgent)
        || window.innerWidth <= 768;
};

// ── Scroll results into view on mobile after analysis ──────────────
window.scrollToResults = () => {
    const el = document.getElementById('results-panel');
    if (el) el.scrollIntoView({ behavior: 'smooth', block: 'start' });
};
