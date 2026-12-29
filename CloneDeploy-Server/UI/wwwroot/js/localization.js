// Only application-owned text is translated. Arguments remain plain text.
(() => {
    const resources = JSON.parse(document.getElementById('cd-localization').textContent);
    window.cloneDeployText = (key, ...args) => (resources[key] ?? key)
        .replace(/\{(\d+)\}/g, (match, index) => index < args.length ? String(args[index] ?? '') : match);
})();

// Use the viewer's time zone, including the offset in effect on the event date.
if (!customElements.get('cd-local-time')) {
    customElements.define('cd-local-time', class extends HTMLElement {
        static observedAttributes = ['datetime'];

        attributeChangedCallback(name, previous, value) {
            this.textContent = value ? new Date(value).toLocaleString(undefined, {
                dateStyle: 'short', timeStyle: 'short'
            }) : '';
        }
    });
}
