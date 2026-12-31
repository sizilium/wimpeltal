// Cloth silhouettes in the centred 192 × 192 menu icons. The two sheets have
// different poses, so a single colour key would also dye hair, skin and cargo.
// Restrict each key to its own fabric. Neutral cloth needs a close outline.
const red = (r,g,b) => r-g > 22 && g-b < (r-g)*.38 && r > b;
const blue = (r,g,b) => b-r > 8 && b-g > 3;
const purple = (r,g,b) => b-g > 8 && b > r*.73;
const plume = (r,g,b) => b-g > 5 && b > r*.5;
const olive = (r,g,b) => g-b > 8 && g > r*.78;
const moss = (r,g,b) => g > r*.70 && g-b > 6;
const grey = (r,g,b) => r-g < 37 && g-b < 22;
const fabric = () => true;

const primary = [
    [red, "M14 70L42 14L120 3L139 20L111 15L88 35L63 80L97 104L127 123L145 83L148 51L181 101L160 120L192 130V192L114 136L86 140L85 108L40 96Z"],
    [blue, "M0 0H130V48L66 77L54 112L152 130L192 147V192H0Z"],
    [fabric, "M0 84V0H139V41Q112 6 33 76Z"],
    [fabric, "M0 116V0H116L134 39Q100 9 60 58L43 70L32 116Z"],
    [red, "M0 0H124L138 32Q98 4 63 52L43 85H0ZM0 165L83 131L121 152L163 130L192 154V192H0Z"],
    [fabric, "M0 81L0 0H93Q77 7 59 33L42 79L57 92L46 113L30 101L18 118L19 99L36 87Z"],
    [grey, "M0 98V0H155V33Q84 2 42 59L18 76ZM25 106L62 110L110 132L123 146L86 156L60 137L21 126Z"],
    [olive, "M0 165Q13 145 41 158L42 192H0Z"],
    [fabric, "M19 133L39 139L76 163L99 174L94 184L78 192L63 180L46 151ZM0 156L24 152L45 169L52 192H0Z"],
    [grey, "M0 0H88L106 25L58 50L38 83L39 109H0ZM0 104L42 116L60 158L42 192H0Z"],
    [blue, "M0 0H192V74L139 111L119 124L134 192H0Z"],
    [fabric, "M0 131L33 102Q71 98 89 117L68 139L87 155L47 166L38 192H0Z"],
    [red, "M0 0H121L132 31Q102 4 61 37L37 89L0 115ZM0 127L31 104L116 130L112 139L64 140L47 184L40 188L37 153ZM184 127L192 147V170L174 155Z"],
    [fabric, "M0 192V144Q37 112 59 171L66 192ZM80 150L110 161L100 174L91 187Z"],
    [fabric, "M0 92V0H128L133 48L105 26Q53 14 29 98Z"],
    [red, "M0 181L44 141L94 145L117 169L148 179L178 159L192 192H0Z"],
    null, null, // Retired occupations
    [grey, "M0 0H82L96 23L59 50L50 85L0 112Z"],
    [red, "M0 0H102L116 24L91 16L66 40L34 81L41 109L0 164Z"],
    [fabric, "M44 91L59 0H137L152 49Q138 14 97 40L84 62L89 121L62 115Z"],
    [moss, "M0 180V135L47 129L82 121L117 132L127 148L122 156L145 161L139 180L134 192H81L76 184L49 170L25 173ZM168 143L192 147V192H174Z"],
    [blue, "M0 85H38V137H0ZM66 135L147 154L192 125V192H87Z"],
    [red, "M0 0H192V103L150 79L97 26L14 81ZM0 105L85 123L123 142L163 119L192 128V192L112 149L67 142L38 146L0 188Z"],
    [purple, "M0 0H192V115L139 88L82 29L43 42ZM0 123L56 124L192 155V192H0Z"]
];

const alternate = [
    [red, "M0 192V165L46 112L62 99L71 35L131 0H156L174 33L150 17L112 42L90 85L112 111L154 141L154 105L181 81L192 192L146 192L144 150L110 143L96 192Z"],
    [blue, "M49 0H153L108 66L87 121L192 144V192H18L29 161L64 136Z"],
    [fabric, "M36 67L52 0H169V45L146 24Q131 16 75 76Z"],
    [fabric, "M20 63L40 0H174L171 40L157 18Q134 11 65 75Z"],
    [olive, "M14 192L42 129L84 115L146 144L161 192Z"],
    [red, "M73 137L104 151L119 164L166 154L192 158V192H116Z"],
    [fabric, "M15 110L54 0H126Q97 8 80 39L60 71L51 103Z"],
    [moss, "M0 128Q47 117 94 147L89 155Q47 132 0 145Z"],
    [red, "M56 141L79 127L124 156L145 140L141 192H93Z"],
    [fabric, "M26 73Q44 2 102 3Q75 18 50 71L37 88Z"],
    [blue, "M0 0H192V112L124 112L192 156V192H171L154 164L58 111L53 192H0Z"],
    [fabric, "M0 177L31 121Q50 98 83 120L102 155L83 157Q47 158 39 192H0Z"],
    [red, "M0 0H123L135 26L109 15L73 32L48 84L0 110ZM0 137L14 132L35 185L0 177ZM85 122L143 137L192 124V178L141 148L99 145Z"],
    [fabric, "M152 125Q163 134 159 164L177 171L182 192L192 189V145ZM130 154L148 160L128 161Z"],
    [blue, "M99 113L192 126V192H100Z"],
    [red, "M68 116L133 132L156 120L182 165L123 160Z"],
    null, null,
    [fabric, "M104 151L175 147L192 171V192H113Z"],
    [red, "M0 0H118L135 34L108 18L92 23L64 56L52 108L0 143Z"],
    [grey, "M0 133L49 134L84 192H0Z"],
    [moss, "M113 146L146 151L166 151L176 192H109Z"],
    [blue, "M98 141L158 148L169 192H90Z"],
    [red, "M0 0H93L35 54L32 103L0 77ZM119 142L192 156V192H119Z"],
    [plume, "M0 0H88L84 13L62 23L44 42L39 58L37 110H0ZM0 102L73 114L154 152L192 145V192H0Z"]
];

const overlay = document.createElement("canvas");
overlay.width = overlay.height = 192;
const painter = overlay.getContext("2d", { willReadFrequently: true });

// Cloth of the brightness `full` takes the pure colour. A lower value makes the
// dark cloth of a small button glow.
export function colorPortrait(context, sheet, cell, team, full = 169) {
    const selection = (sheet === 15 ? primary : alternate)[cell];
    if (!selection) return;
    const [cloth, outline] = selection;
    const size = context.canvas.width;
    painter.setTransform(size / 192, 0, 0, size / 192, 0, 0);
    painter.clearRect(0, 0, 192, 192);
    painter.fill(new Path2D(outline));
    tint(context, team, full, cloth, painter.getImageData(0, 0, size, size).data);
}

// Only the enamel and crystal facets are cyan. Keep the blades, trim and
// tiny white reflections neutral, even when the player's colour changes.
export function colorEmblem(context, team) {
    tint(context, team, 160, (r,g,b) => Math.min(g,b) - r > 24);
}

function tint(context, team, full, cloth, mask) {
    const size = context.canvas.width;
    const pixels = context.getImageData(0, 0, size, size);
    const data = pixels.data;
    const rgb = [team >> 16 & 255, team >> 8 & 255, team & 255];
    for (let i = 0; i < data.length; i += 4) {
        const r = data[i], g = data[i+1], b = data[i+2];
        if ((mask && !mask[i+3]) || !data[i+3] || !cloth(r,g,b)) continue;
        // Preserve the printed shadows, fold contrast and glints on the cloth.
        const light = (r + 2*g + b + Math.max(r,g,b)) / 5;
        const weight = (mask ? mask[i+3]/255 : 1) * Math.min(.89, Math.max(0, (light - 20) / 32));
        for (let j = 0; j < 3; ++j) {
            const color = light < full ? rgb[j]*light/full : rgb[j]+(255-rgb[j])*(light-full)/(255-full);
            data[i+j] += (color-data[i+j])*weight;
        }
    }
    context.putImageData(pixels, 0, 0);
}
