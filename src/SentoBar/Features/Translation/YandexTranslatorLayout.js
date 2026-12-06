(() => {
    if (window !== window.top || !["translate.yandex.ru", "translate.yandex.com"].includes(location.hostname)) return;
    if (location.pathname !== "/" || document.getElementById("sentobar-yandex-layout")) return;

    // Keep the site's editors and popups in their original DOM. The rules only
    // apply while the translation form exists, including during client navigation.
    const form = "html[data-sentobar-translator='compact']:has(#translator #textarea):has(#translator #langsPanel)";
    function install() {
        if (document.getElementById("sentobar-yandex-layout")) return true;
        if (!document.querySelector("#translator #textarea") || !document.querySelector("#langsPanel #dstLangButton")) return false;
        const style = document.createElement("style");
        style.id = "sentobar-yandex-layout";
        style.textContent = `
            ${form} :is(body > header.header, #verticalMenu, #verticalMenuNavTooltip,
                .page > .side-block, #popularTranslations, #footer, #gptTutorEntry,
                #historyRecentReact, #relatedContent, #dstCarouselSection, #complaints) {
                display: none !important;
            }
            ${form}, ${form} > body {
                overflow: hidden !important;
            }
            ${form} .page_text {
                margin: 0 !important;
                padding: 0 !important;
                height: 100dvh !important;
                max-height: none !important;
                overflow-x: hidden !important;
                overflow-y: auto !important;
            }
            ${form} .page-content-wrapper {
                width: 100% !important;
                min-width: 0 !important;
                margin: 0 !important;
            }
            ${form} #translator .box-container {
                min-height: 0 !important;
            }
            ${form} #translator .box-wrapper {
                min-height: 136px !important;
            }
            ${form} #dstTextField > div:first-child {
                min-height: 112px !important;
            }
            ${form} #srcLabel, ${form} #textbox .textlayer_src {
                font-size: 18px !important;
                line-height: 24px !important;
            }
            ${form} :is(#srcLangSelect, #dstLangSelect)[aria-hidden="false"] {
                box-sizing: border-box !important;
                max-height: calc(100dvh - 60px) !important;
                overflow-y: auto !important;
            }
        `;
        document.head.append(style);
        document.documentElement.dataset.sentobarTranslator = "compact";
        return true;
    }

    if (!install()) {
        const observer = new MutationObserver(() => {
            if (install()) observer.disconnect();
        });
        observer.observe(document.documentElement, { childList: true, subtree: true });
        window.setTimeout(() => observer.disconnect(), 20000);
    }
})();
