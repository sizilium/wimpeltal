// The platform's native emoji font can turn flags into two-letter codes.
// Keep the small marks local so the language chooser also works offline.
const flags = {
    system: '<g fill="none" stroke="#f6cb76" stroke-width="1.7"><circle cx="15" cy="10" r="9"/><ellipse cx="15" cy="10" rx="4.3" ry="9"/><path d="M6 10h18M8 5h14M8 15h14"/></g>',
    de: '<path fill="#151515" d="M0 0h30v7H0z"/><path fill="#d92029" d="M0 7h30v7H0z"/><path fill="#ffce24" d="M0 14h30v6H0z"/>',
    en: '<rect width="30" height="20" fill="#153571"/><path stroke="white" stroke-width="4" d="m0 0 30 20M30 0 0 20"/><path stroke="#ce203e" stroke-width="1.6" d="m0 0 30 20M30 0 0 20"/><path stroke="white" stroke-width="7" d="M15 0v20M0 10h30"/><path stroke="#ce203e" stroke-width="4" d="M15 0v20M0 10h30"/>',
    it: tricolour("#009246","#ce2b37"),
    fr: tricolour("#173a8e","#ed2939"),
    nl: '<path fill="#ae1c28" d="M0 0h30v6.7H0z"/><path fill="#21468b" d="M0 13.3h30V20H0z"/>',
    es: '<rect width="30" height="20" fill="#b60924"/><path fill="#ffc400" d="M0 5h30v10H0z"/><path fill="#b60924" d="M6 8h4v4l-2 1-2-1zm0-2h4v1H6z"/><path stroke="white" d="M5 8v4m6-4v4"/>',
    pt: '<rect width="30" height="20" fill="#009c3b"/><path fill="#ffdf00" d="M2 10 15 2l13 8-13 8z"/><circle cx="15" cy="10" r="4.8" fill="#002776"/><path stroke="white" fill="none" d="M10.4 8.6q5 0 9 3.6"/>',
    pl: '<path fill="#dc143c" d="M0 10h30v10H0z"/>',
    tr: '<rect width="30" height="20" fill="#e30a17"/><circle cx="11" cy="10" r="5.3" fill="white"/><circle cx="12.5" cy="10" r="4.3" fill="#e30a17"/><path fill="white" d="m15.5 10 2.1-.7V7l1.4 1.9 2.1-.7-1.3 1.8 1.3 1.8-2.1-.7-1.4 1.9V10.7z"/>',
    zh: '<rect width="30" height="20" fill="#de2910"/><path fill="#ffde00" d="M5 2l1 3h3L6.5 7l1 3L5 8l-2.5 2 1-3L1 5h3z"/><g fill="#ffde00"><circle cx="10" cy="2" r="1"/><circle cx="13" cy="4" r="1"/><circle cx="13" cy="7" r="1"/><circle cx="10" cy="10" r="1"/></g>',
    hi: '<rect width="30" height="20" fill="#fff"/><path fill="#ff9933" d="M0 0h30v6.7H0z"/><path fill="#138808" d="M0 13.3h30V20H0z"/><circle cx="15" cy="10" r="2.7" fill="none" stroke="#000080"/><path stroke="#000080" stroke-width=".6" d="M12.5 10h5m-2.5-2.5v5m-2-4.5 4 4m0-4-4 4"/>',
    ar: '<rect width="30" height="20" fill="#fff"/><path fill="#00732f" d="M0 0h30v6.7H0z"/><path d="M0 13.3h30V20H0z"/><path fill="#ff0000" d="M0 0h7v20H0z"/>',
    sv: '<rect width="30" height="20" fill="#006aa7"/><path stroke="#fecc02" stroke-width="4" d="M11 0v20M0 10h30"/>'
};
function tricolour(left,right) {
    return '<path fill="'+left+'" d="M0 0h10v20H0z"/><path fill="'+right+'" d="M20 0h10v20H20z"/>';
}

export function languagePicker(title, automatic, selected, change) {
    const names = {system:automatic,de:"Deutsch",en:"English",it:"Italiano",fr:"Français",
        es:"Español",nl:"Nederlands",pt:"Português",pl:"Polski",tr:"Türkçe",sv:"Svenska",zh:"简体中文",hi:"हिन्दी",ar:"العربية"};
    const picker = document.createElement("div"), current = document.createElement("button");
    const list = document.createElement("div");
    picker.className = "language-picker";
    current.id = "game-language";
    current.type = "button";
    current.value = selected;
    current.setAttribute("aria-haspopup","listbox");
    current.setAttribute("aria-controls","language-list");
    current.setAttribute("aria-label",title+" · "+names[selected]);
    current.setAttribute("aria-expanded","false");
    list.id = "language-list";
    list.hidden = true;
    list.setAttribute("role","listbox");
    list.setAttribute("aria-label",title);
    function fill(el,code) {
        const mark=document.createElementNS("http://www.w3.org/2000/svg","svg");
        mark.setAttribute("viewBox","0 0 30 20");
        mark.setAttribute("aria-hidden","true");
        mark.innerHTML = flags[code];
        el.append(mark,document.createTextNode(names[code]));
    }
    fill(current,selected);
    const options = Object.keys(names).map(code=>{
        const button = document.createElement("button");
        button.type = "button";
        button.value = code;
        button.tabIndex = -1;
        button.setAttribute("role","option");
        button.setAttribute("aria-selected",String(code===selected));
        fill(button,code);
        button.onclick = () => {
            toggle(false);
            if (code !== selected) change(code);
        };
        list.append(button);
        return button;
    });
    function toggle(show) {
        list.hidden = !show;
        current.setAttribute("aria-expanded",String(show));
        if (show) {
            const rect=current.getBoundingClientRect();
            const below=innerHeight-rect.bottom;
            const above=rect.top > below;
            // If neither side fits, let the list cover the trigger like a native
            // select. Only genuinely short screens need to scroll.
            list.style.maxHeight=Math.max(88,innerHeight-24)+"px";
            list.style.right=Math.max(8,innerWidth-rect.right)+"px";
            if (list.showPopover) list.showPopover();
            const height=list.getBoundingClientRect().height;
            const edge=above ? rect.top-height-4 : rect.bottom+4;
            list.style.top=Math.max(12,Math.min(edge,innerHeight-height-12))+"px";
            list.querySelector('[aria-selected=true]').focus();
        } else {
            if (list.hidePopover && list.matches(":popover-open")) list.hidePopover();
            current.focus({preventScroll:true});
        }
    }
    if (list.showPopover) {
        list.popover = "auto";
        list.addEventListener("toggle",event=>{
            if (event.newState==="closed") {
                list.hidden=true;
                current.setAttribute("aria-expanded","false");
            }
        });
        current.popoverTargetElement = list;
    }
    current.onclick = event=>{ event.preventDefault(); toggle(list.hidden); };
    if (!list.showPopover) picker.onfocusout = e=>{
        if (!list.hidden && !picker.contains(e.relatedTarget)) {
            list.hidden=true;
            current.setAttribute("aria-expanded","false");
        }
    };
    picker.onkeydown = event=>{
        if (event.key==="Escape" && !list.hidden) {
            event.preventDefault();
            event.stopPropagation();
            toggle(false);
            return;
        }
        if (!["ArrowDown","ArrowUp","End","Home"].includes(event.key)) return;
        event.preventDefault();
        if (list.hidden) return toggle(true);
        const index = options.indexOf(document.activeElement);
        options[event.key==="Home"?0:event.key==="End"?options.length-1:
            (index+(event.key==="ArrowDown"?1:-1)+options.length)%options.length].focus();
    };
    picker.append(current,list);
    return picker;
}
