(() => {
    if (location.origin !== "https://translate.google.com" || location.pathname !== "/") return;
    const root = document.documentElement;
    if (root.dataset.sentobarTranslator === "compact") return;

    function showEditor() {
        if (root.dataset.sentobarTranslator === "compact") return true;
        const editor = document.querySelector("[role=main] textarea[role=combobox]");
        const main = editor?.closest("[role=main]");
        if (!main?.querySelector("[role=region]") || !document.querySelector("header#gb")) return false;

        // Keep the site's editor, language pickers, result and overlays in their original DOM.
        // Only known site chrome is hidden. Unrecognized or consent pages keep their UI.
        const style = new CSSStyleSheet();
        style.replaceSync(`
            html[data-sentobar-translator="compact"]:has([role=main] textarea[role=combobox]) {
                & header#gb,
                & .VjFXz,
                & .hgbeOc:has(nav),
                & nav[jsname=sMTyfe],
                & [role=main] .HWmS8,
                & .ef1twd {
                    display: none !important;
                }
                & [role=main] c-wiz:has(> span textarea) {
                    min-height: 100px !important;
                }
                & [role=main] textarea {
                    font-size: 19px;
                    line-height: 1.35;
                }
            }
        `);
        document.adoptedStyleSheets = [...document.adoptedStyleSheets, style];
        root.dataset.sentobarTranslator = "compact";
        return true;
    }

    if (!showEditor()) {
        // Google's first paint can precede hydration of the translation widget.
        const observer = new MutationObserver(() => {
            if (showEditor()) observer.disconnect();
        });
        observer.observe(root, {childList: true, subtree: true});
        setTimeout(() => observer.disconnect(), 15000);
    }
})();
