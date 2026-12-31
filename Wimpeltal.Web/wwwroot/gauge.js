// Each dial needs its own paint reference, including those in the comparison.
let serial = 0;
export function brassGauge(sword = false) {
    const dial = document.createElement("span");
    dial.setAttribute("role","img");
    const brass = "gauge-brass-" + ++serial;
    dial.innerHTML = `<svg viewBox="0 0 128 ${sword ? 74 : 92}" aria-hidden="true">
        <defs>
            <linearGradient id="${brass}" x2="0" y2="1">
                <stop stop-color="#ffe4a0"/><stop offset=".48" stop-color="#c88a39"/>
                <stop offset=".8" stop-color="#925420"/><stop offset="1" stop-color="#ffce77"/>
            </linearGradient>
        </defs>
        <path d="M5 63a59 59 0 0 1 118 0q0 5-5 5H10q-5 0-5-5Z" fill="#12261f" stroke="#432919" stroke-width="6"/>
        <path d="M5 63a59 59 0 0 1 118 0q0 5-5 5H10q-5 0-5-5Z" fill="none" stroke="url(#${brass})" stroke-width="3"/>
        <g fill="none" stroke-width="14">
            <path d="M19 62A45 45 0 0 1 40 25" stroke="#e56449"/>
            <path d="M43 23A45 45 0 0 1 85 23" stroke="#ffce50"/>
            <path d="M88 25A45 45 0 0 1 109 62" stroke="#78c96b"/>
            <path d="M15 61a49 49 0 0 1 98 0" stroke="#fff4b7" opacity=".37" stroke-width="2"/>
        </g>
        <path d="M64 28v6M34 46l5 3M94 46l-5 3" stroke="#ffe0a6" stroke-width="2"/>
        <g class="gauge-needle">
            ${sword ? `<path d="M58 50V21L64 9L70 21V50Z" fill="#fff3cd" stroke="#382319" stroke-width="2.5"/>
            <path d="M64 13L68 22V48H64Z" fill="#a2c6cc"/>
            <path d="M52 51L53 45L64 47L75 45L76 51H67V59H61V51Z" fill="url(#${brass})" stroke="#382319" stroke-width="2"/>` :
            `<path d="M60 59L64 14L68 59Z" fill="#fff3cd" stroke="#442b16" stroke-width="2" stroke-linejoin="round"/>`}
        </g>
        <circle cx="64" cy="59" r="6.5" fill="url(#${brass})" stroke="#482c16" stroke-width="2"/>
    </svg>`;
    return dial;
}
