const fileInput = document.getElementById('itLyricFile');
fileInput.addEventListener('change', async () => {
    const file = fileInput.files[0];
    if (!file) return;
    const words = document.getElementById('itWords');
    try {
        if (file.size > 128000) throw new Error();
        const text = new TextDecoder('utf-8', { fatal: true }).decode(await file.arrayBuffer());
        if (text.length > words.maxLength) throw new Error();
        const title = 'Replace the lyrics in this form?';
        if (!words.value || (window.itFeedback
            ? await window.itFeedback.ask(title, 'The imported lyrics will replace your current text.', 'Replace lyrics')
            : window.confirm(title))) words.value = text;
    } catch { alert('Choose a UTF-8 file of up to 32,000 characters.'); }
    fileInput.value = '';
});
document.querySelectorAll('[data-ms]').forEach(button => button.addEventListener('click', () => {
    const audio = document.querySelector('audio');
    audio.currentTime = Number(button.dataset.ms) / 1000;
    audio.play().catch(() => {});
}));
