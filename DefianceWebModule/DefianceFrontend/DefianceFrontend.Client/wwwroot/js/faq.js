// Smooth-scrolls the FAQ content to a topic section; Blazor's router would
// otherwise treat hash links as page navigation.
window.defianceFaqScroll = (id) => {
    const el = document.getElementById(id);
    if (el) el.scrollIntoView({ behavior: "smooth", block: "start" });
};
