import { drawCutLog } from "./cargo.js";
// Atlas indices follow Map.Object minus eight. All coordinates use map units.
// Generate once at atlas creation, with the same density as painted trees.
// The mining menu and the terrain share the very same survey stake drawing.
const surveySigns = { GoldMine:104, IronMine:106, CoalMine:108, StoneMine:110 };
export function mineSign(key) {
    const id = surveySigns[key];
    return id ? landscapeCanvas(id, 8, 9, null, null, 14) : null;
}

function landscapeCanvas(id, w, h, forest, birch, density = 4) {
    const canvas = document.createElement("canvas");
    canvas.width = w * density;
    canvas.height = h * density;
    const ctx = canvas.getContext("2d");
    ctx.scale(density, density);
    ctx.lineJoin = ctx.lineCap = "round";
    const bark = "#492d21", wood = "#a45d31", gold = "#efb76a", sun = "#ffdf9a";
    function line(color, width, x, y, ...points) {
        ctx.beginPath();
        ctx.moveTo(x, y);
        for (let i = 0; i < points.length; i += 2) ctx.lineTo(points[i], points[i + 1]);
        ctx.strokeStyle = color;
        ctx.lineWidth = width;
        ctx.stroke();
    }
    function fill(color, path, border, width = .35) {
        ctx.fillStyle = color;
        ctx.fill(path);
        if (border) {
            ctx.strokeStyle = border;
            ctx.lineWidth = width;
            ctx.stroke(path);
        }
    }
    function oval(color, x, y, rx, ry, rotation = 0, outline) {
        const path = new Path2D();
        path.ellipse(x, y, rx, ry, rotation, 0, Math.PI * 2);
        fill(color, path, outline);
    }
    function shape(color, path, outline, width) {
        fill(color, new Path2D(path), outline, width);
    }
    function cross() {
        // Chamfered ends, left-lit grain, forged iron pin and a snowy stone foot.
        oval("#3340455c", 10.3, 13.2, 5.3, .65);
        shape("#613e2e", "M8 12V7H4V4.5L5 4H8V1L9 .5H11V4H15V6.6L14 7H11V12Z", bark, .55);
        shape(wood, "M8 1H10V12H8Z M4 4.5H14V7H4Z");
        shape(gold, "M8 1L9 .5H11L10 1Z M4 4.5L5 4H8V4.5Z M10 4H15L14 4.5H10Z");
        line(sun, .33, 8.25, 1.3, 8.25, 4.3, 4.3, 4.7, 4.3, 6.6);
        line(gold, .33, 8.3, 7.1, 8.3, 11.5);
        line("#743521", .32, 9, 11, 9.4, 8, 9.2, 7);
        line("#743521", .35, 4.3, 6.4, 6, 6.5, 12, 6.2);
        line("#a56b418b", .22, 10.27, 1.5, 10.14, 3.1, 10.38, 3.74);
        oval("#724324", 9.18, 9.1, .28, .39, -.18);
        line(sun, .32, 10, 4.7, 13.8, 4.7);
        oval("#453d39", 9.1, 5.55, 1, 1, 0, bark);
        oval("#d69546", 9, 5.5, .7, .7);
        oval("#ffeda8", 8.9, 5.3, .36, .36);
        shape("#706f6b", "M5 13L6 11L8 10L10 11L11 10L13.5 11L14 13L10 14Z", "#484341");
        shape("#a4a5a2", "M5 13L6 11L8 10L9 12L8 13.5Z M10 11L11 10L13.5 11L12 13Z");
        shape("#f1f5fa", "M5.7 11.6L6.4 10.8L8 10L9.6 11L8.3 10.8L7 11.7Z M10 11L11 10L13 10.7L11 10.6Z");
        line("#4e585a", .25, 11.7, 12.95, 12.1, 12.3, 13.3, 12.48);
        line("#bfdbeb", .25, 6.2, 12.1, 7.2, 11.8, 7.5, 10.9);
    }
    // Local origin is the foot of the live tree. The trunk in the painted
    // fir is about 3.5 world units across, including the bark.
    function stump(x, y) {
        ctx.save();
        ctx.translate(x, y);
        oval("#54361355", .15, .25, 2.9, .72);
        shape("#764125", "M-1.6 -2.15 Q-1.45 -.65 -2.65 .1 L-1.22 -.04 L-1.43 .55 L-.1 .22 L.7 .84 L1.08 .22 L2.48 .37 Q1.38 -.9 1.6 -2.15Z", bark, .21);
        line("#cf8640", .3, -1.27,-1.95, -1.38,-.62, -1.98,-.18);
        line("#b26e35", .4, -.56,-1.5, -.7,-.38, -1.03,.07);
        line(bark,.27,.88,-1.53,.72,-.52,1.19,-.05);
        line("#e3a053",.21,-.1,-1.2,.08,-.17,.57,.37);
        oval("#e7ab60",0,-2.16,1.68,.76,0,bark);
        oval("#ffe2a1",-.06,-2.26,1.36,.51);
        oval("#bc783e",0,-2.21,.89,.34);
        oval("#f5c97d",0,-2.21,.58,.23);
        oval("#a76135",-.19,-2.24,.17,.10);
        line("#67331c",.16,.55,-2.19,1.29,-1.77);
        line("#e4b16b",.16,.63,-2.28,1.37,-1.84);
        line("#789443",.28,-1.24,.18,-.85,.22,-.59,.04);
        oval("#c2ad61",1.29,.25,.24,.11,-.36);
        for (const [a,b] of [[-2.26,.6],[1.65,.67],[2.49,-.1]]) {
            line("#43651f",.24,a,b,a-.27,b-.57);
            line("#a4c448",.17,a,b,a+.2,b-.81);
        }
        ctx.restore();
    }
    function bones() {
        if (id === 79) ctx.setTransform(-4, 0, 0, 4, w * 4, 0);
        oval("#3b392950",8.7,10.9,6.9,1.44,.08);
        line(bark, 1.6, 4, 10, 10, 7, 16, 9);
        line("#f1dbac", .86, 4, 10, 10, 7, 16, 9);
        for (let i = 0; i < 4; ++i) {
            const x = 8 + i * 1.8;
            line("#856948", 1.4, x, 11, x + 1, 9, x, 7 + i * .35);
            line("#f1dbac", .8, x, 11, x + 1, 9, x, 7 + i * .35);
            line("#fff1ce", .24, x + .39, 9.48, x + .82, 8.82);
        }
        shape("#efd8aa", "M2 5Q3 8 5 7Q8 6 8 10L5 13L3 12L4 9Q1 8 2 5Z", bark);
        oval("#654434", 5.5, 9, .85, .6);
        line("#b99863", .26, 3.65, 11.4, 4.45, 11.83, 5.06, 11.32);
        oval("#e2c78c",14.4,12.12,.63,.26,.34,"#786149");
    }
    function dryPlant() {
        if (id === 84) {
            oval("#3d342b55",8.6,19,4.1,.65);
            for (const [x, y, a, b, u, v] of [[8,19,9,8,6,2],[8,15,4,11,3,6],[9,10,13,8,15,4],[4,11,2,10,1,8],[8,7,11,4,11,1]]) {
                line(bark, x === 8 ? 2 : 1, x,y,a,b);
                line(wood, x === 8 ? 1.3 : .5, x-.35,y,a-.35,b);
                line(bark, .6, a,b,u,v);
                line("#d29b63", .23, a-.14,b-.1, u-.14,v+.34);
            }
            return;
        }
        if (id === 83) ctx.setTransform(-4, 0, 0, 4, w * 4, 0);
        // Rounded stroke caps extend below the last control point.
        oval("#293a285b",8.45,20.6,4.25,.95);
        const skin = ctx.createLinearGradient(5.7,0,10.3,0);
        skin.addColorStop(0,"#83aa41");
        skin.addColorStop(.42,"#679932");
        skin.addColorStop(1,"#416f2d");
        for (const branch of [[8,14,4,13,3,11,3,8], [8,11,13,10,14,8,14,5], [8,19,8,4]]) {
            const size = branch.length === 4 ? 5 : 3.5;
            line("#2a4420", size, ...branch);
            line(branch.length === 4 ? skin : "#609334", size - .9, ...branch);
            ctx.translate(-.75, -.16);
            line("#b7ce56", .7, ...branch);
            ctx.translate(.75, .16);
        }
        for (let y = 4; y < 18; y += 2) line(sun, .34, 8.8, y, 9.3, y - .5);
        for (const [x,y] of [[3,9],[4.4,12.85],[13.65,6.5],[12.85,9.72]])
            line("#d3ce8a", .21, x,y,x-.37,y-.35);
        oval("#c5372b", 7.5, 1.9, 1.3, 1.2);
        oval("#ffad44", 7.1, 1.4, .7, .5);
        oval("#9e3328", 7.92, 2.18, .49, .44);
    }
    function sandstone(step) {
        // Break off projecting layers from the worker-facing (lower right)
        // edge. Each strike exposes a fresh ledge within the shrinking tile.
        ctx.save();
        ctx.scale(w/32,h/24);
        const lip = 31 - step*.93;
        const crack = 5 + step*1.77;
        ctx.beginPath();
        ctx.moveTo(0,0); ctx.lineTo(32,0);
        ctx.lineTo(32,crack); ctx.lineTo(lip,crack+1);
        ctx.lineTo(lip-1.4,crack+3); ctx.lineTo(lip+.3,crack+4);
        ctx.lineTo(lip-2.3,24); ctx.lineTo(0,24);
        ctx.closePath(); ctx.clip();
        ctx.drawImage(forest.image,...forest.cells[7],0,0,32,24);
        ctx.globalCompositeOperation = "source-atop";
        line("#7e402bd9",.76,lip-1,crack+2,lip-5,crack+2.5,lip-7,crack+2.2,lip-10,crack+4);
        line("#ffe8ae",.49,lip-1,crack+1.5,lip-5,crack+2,lip-7,crack+1.7);
        ctx.restore();
        if (step) {
            oval("#633e26",w*.89,h*.93,.97,.41);
            oval("#f1ba7b",w*.89,h*.92,.81,.39);
        }
    }

    // Nine stones. The rock with eight stands unchanged at the foot, so the
    // first cut takes away only the crag behind it.
    function largeRock(sandy) {
        const group = forest.cells[sandy ? 7 : 6];
        ctx.imageSmoothingQuality = "high";
        const crag = sandy ? [1,.2,32,24] : [.2,.2,33.6,24];
        ctx.drawImage(forest.image, ...group, ...crag);
        // The crag lies in the shade of the rock in front of it.
        ctx.globalCompositeOperation = "source-atop";
        const shade = ctx.createRadialGradient(20,17,6,20,17,16);
        shade.addColorStop(0, sandy ? "#7a3a1fc0" : "#1d2f42c0");
        shade.addColorStop(1, sandy ? "#7a3a1f00" : "#1d2f4200");
        ctx.fillStyle = shade;
        ctx.fillRect(0,0,w,h);
        ctx.globalCompositeOperation = "source-over";
        ctx.drawImage(forest.image, ...group, 3,3,32,24);
        if (!sandy) ctx.drawImage(forest.image, ...forest.cells[8], .2,19.4,9.4,6.8);
    }

    function log(tree = id, cuts = 0, pale = false) {
        const stage = (tree - 85) % 5;
        if (stage === 4) return stump(4, 4);
        const pine = tree < 90;
        const sheet = pale ? birch : forest;
        ctx.translate(8, 34);
        stump(0, 0);
        ctx.imageSmoothingQuality = "high";
        // Keep the cut at the root as the crown falls, then remove the
        // limbs and shorten the log in the same direction on the ground.
        if (stage === 0) {
            ctx.save();
            ctx.translate(.5, -1.9);
            ctx.rotate(pale ? .51 : .64);
            ctx.drawImage(sheet.image, ...sheet.cells[pine ? 1 : 0], -11,-32,22,32);
            ctx.restore();
            return;
        }
        if (stage === 3) {
            oval("#33291a60",4.65,.15,6.6,.97);
            drawCutLog(ctx);
            return;
        }
        const end = stage === 1 ? 27 : 19;
        oval("#33291a60", (end + 3) / 2, .15, (end - 2) / 2, .97);
        // Six axe contacts along the trunk. The uncut crown stays anchored,
        // with staggered tips and a small overhang at the next branch.
        const joints = [4,8,12,16,20,26];
        if (stage === 1 && cuts < joints.length) {
            ctx.save();
            if (cuts || !pine) {
                const x = Math.max(pine ? 0 : 9.5, joints[cuts] - 1.6);
                ctx.beginPath();
                ctx.moveTo(33,-9);
                for (let y = -9, j = 0; y < 7; y++, j++) {
                    const overhang = Math.abs(y + 1.5) * .42;
                    ctx.lineTo(x - overhang + Math.sin(j * 2.3 + cuts) * .78, y);
                }
                ctx.lineTo(33,6);
                ctx.clip();
            }
            ctx.translate(1.8,-1.15);
            ctx.transform(0,.47,-.89,-.06,0,0);
            ctx.drawImage(sheet.image, ...sheet.cells[pine ? 1 : 0], -11,-32,22,32);
            ctx.restore();
        }
        const tip = stage === 1 && cuts < joints.length ? Math.min(end, Math.max(pine ? 6 : 13, joints[cuts] + 2)) : end;
        const grain = ctx.createLinearGradient(0,-3.1,0,.2);
        for (const [at,tone] of [[0,"#d19855"],[.33,pine ? "#985125" : "#9e6236"],[1,bark]])
            grain.addColorStop(at,tone);
        shape(grain,`M3 -3 L${tip} -2.7 V-.33 L3 0Z`,bark,.23);
        line(gold,.2,3,-2.62,6,-2.54,tip-1,-2.3);
        line(bark,.23,4,-1,7,-1.32,tip-.85,-1.03);
        line("#d39a65",.18,5,-1.89,tip*.62,-2.05,tip-.72,-1.86);
        oval("#65412c",tip-2.5,-1.31,.81,.33,.15);
        oval("#b67745",tip-2.63,-1.36,.43,.16,.15);
        if (pale) {
            const ivory = ctx.createLinearGradient(0,-3,0,0);
            ivory.addColorStop(0,"#fff9d7"); ivory.addColorStop(.55,"#e6d6b4"); ivory.addColorStop(1,"#877869");
            shape(ivory,`M3 -3 L${tip} -2.7 V-.33 L3 0Z`,bark,.21);
            for (let x=5; x<tip-.5; x+=3)
                line("#4c3c30",.38,x,-2.6+(x%2),x+.22,-1.65+(x%2));
        }
        oval(gold,3,-1.5,.98,1.55,0,bark);
        oval("#ffe1a1",2.94,-1.54,.65,1.14);
        oval(wood,3,-1.5,.28,.57);
        line("#a9693c",.16,3,-2.67,2.88,-2.19,3.02,-1.95);
        // The broadleaf painting leaves a bare fork at its base. Give the
        // first two swings a visible limb there too.
        if (stage === 1 && !pine) {
            for (let i = cuts; i < 2; i++) {
                const x = joints[i], side = i === 0 ? -1 : 1;
                const y = -1.5 + side * 3.6;
                line(bark,.89,x,-1.5+side,x+1.36,y,x+4,y+side*.65);
                line(wood,.5,x,-1.5+side,x+1.36,y,x+4,y+side*.65);
                for (let j=0; j<6; j++) {
                    const a=x+2+j*.7, b=y+Math.sin(j*3.5)-side*.18*j;
                    oval("#254821",a,b,1.38,.84,side*.48);
                    oval(j%2 ? "#79a626" : "#567e24",a+.17,b-.32,1.14,.68,side*.48);
                    oval("#b5c72e",a+.23,b-.63,.66,.31,side*.48);
                }
            }
        }
        // Fresh cuts and chips stay at their original positions as the
        // worker trims the remaining sections back towards the stump.
        for (let i = 0; i < (stage === 1 ? cuts : joints.length); i++) {
            const x = joints[i], side = i % 2 ? -1 : 1;
            if (x < end) {
                oval(bark,x,-1.5 + side*.93,.76,.42,side*.36);
                oval(sun,x-.04,-1.59 + side*.93,.56,.29,side*.36);
            }
            oval(gold,x-.4,1.34+side*.46,.52,.18,side*.65);
            oval(pine ? "#34532b" : "#597226",x+.8,1.48-side*.72,.62,.23,-side*.54);
        }
        for (let i=0; i<stage*3; i++)
            oval(i%2 ? gold : wood, 2+i*.86, 1+Math.sin(i*5)*.74, .39,.15,i*.65);
    }
    function field() {
        const stage = id === 103 ? -1 : id < 103 ? id - 97 : id - 107;
        // Keep the furrows centred on the field tile, including after harvest.
        const base = h - 6, middle = w / 2;
        oval("#362e2456",middle+.25,base+.48,middle-.65,5.32);
        const soil = ctx.createLinearGradient(0,base-5,0,base+5);
        soil.addColorStop(0,"#9a6944");
        soil.addColorStop(.55,"#805137");
        soil.addColorStop(1,"#64412e");
        oval(soil,middle,base,middle-.6,5.1);
        // Four staggered rows. Keep roots and the direction of each ear
        // fixed across growth stages so the crop grows in place.
        const ripe = stage >= 8, headed = stage >= 6;
        for (let row=0; row<4; row++) {
            const y = base-3.3 + row*2.18;
            const inset = row===0 || row===3 ? 4 : 2;
            line("#482b21b0",.55,inset,y+.4,middle,y+.32,w-inset,y+.45);
            line("#c48453",.29,inset,y,middle,y-.1,w-inset,y);
            const count = inset===4 ? 23 : 27;
            for (let i=0; i<count; i++) {
                const seed = i*13.76+row*18.41;
                const sway = Math.sin(seed), shade = Math.cos(seed*3.13);
                const x = inset+.35 + i*(w-2*inset-1)/(count-1) + (row%2)*.33 + .18*shade;
                const root = y+.35*Math.sin(seed*2.4);
                const lean = .58*sway+.23;
                const height = 1.05+.28*shade+Math.max(0,stage)*(.69+.07*Math.cos(seed*1.53));
                const tx = x+lean, ty = root-height;
                const stalk = stage<0 || ripe ? (shade>0 ? "#d6993d" : "#ad702c") : "#537a2a";
                const light = ripe ? (sway>0 ? "#ffdc83" : "#f5bf55") : "#b3c456";
                oval("#39271d85",x+.15,root+.1,.46,.15);
                line(stalk,.33,x,root,x+lean*.27,root-height*.53,tx,ty);
                if (stage<0) {
                    line("#f5c774",.21,x,root-.14,tx,ty);
                    if (shade>.25) line("#e2aa5e",.17,x-.6,root+.3,x+.85,root+.57);
                    continue;
                }
                for (const side of [-1,1]) {
                    const start = root-height*(side<0 ? .23+.13*shade : .4+.1*sway);
                    const len = Math.min(2.15,height*.56)*(.84+.23*shade*side);
                    const spread = .62+.23*sway*side;
                    line(side<0 ? light : stalk,.21,x+lean*.2,start,
                        x+side*spread*.44,start-len*.72,x+side*spread,start-len);
                }
                if (!headed) continue;
                // Alternating kernels and fine awns catch sunlight like the
                // thatch at the farm. Leave gaps between neighbouring ears.
                const tilt = lean*.45;
                line(stalk,.26,tx,ty+.2,tx+tilt,ty-1.42);
                for (let k=0; k<5; k++) {
                    const side = k%2 ? 1 : -1, u = k*.27;
                    const gx = tx+tilt*u*.7, gy = ty-u;
                    line(side<0 ? light : ripe ? "#e9a83f" : "#94a73d",.27,
                        gx,gy,gx+side*.21+tilt*.21,gy-.34);
                }
                line(ripe ? "#ffe8a3" : "#d4d974",.14,tx+tilt*.78,ty-1.1,tx+tilt*1.48,ty-1.92);
            }
        }
    }
    function sign() {
        // A small split stake with the sample on top, no signboard.
        oval("#3a3c275d",4.3,7.98,1.85,.4,.05);
        line(bark, 1.25, 4, 7.6, 4, 2.7);
        line(gold, .44, 3.8, 7.45, 3.8, 3);
        line("#d8a566",.2,4.13,5.56,4.22,4.65);
        if (id === 112) {
            line("#ebd3a1", .8, 3, 2.6, 5, 2.6);
            return;
        }
        const ore = ["#ffdc16", "#a75535", "#323344", "#8998a0"][(id-104) >> 1];
        ctx.translate(4, 2.7);
        ctx.scale(.79,.76);
        if (id % 2) ctx.scale(.62,.62);
        shape(ore, "M-4 1L-2 -2L1 -3L4 0L3 2L-1 3Z", bark, .5);
        if (id === 104 || id === 105) {
            // A broad sunlit face and a sharp glint survive even on the small nugget.
            shape("#fff98a", "M-3.55 .65L-1.85 -1.8L.7 -2.62L0 -.1Z");
            shape("#e99505", "M0 .08L3.64 .03L2.8 1.82L-.72 2.62Z");
            line("#fffff5", .8, -2.55, -.38, -1.66, -1.55, .1, -2.16);
            line("#fff574", .42, 1.12, 1.88, 2.66, 1.54);
            return;
        }
        shape("#ffffff7d", "M-4 1L-2 -2L1 -3L0 0Z");
        shape("#1b19173d", "M0 0L4 0L3 2L-1 3Z");
        line("#ffffff96",.24,-2.88,.39,-1.65,-1.62,.65,-2.58);
        line("#312b325c",.21,-.35,2.18,.8,1.29,1.64,1.54);
    }
    // A quadratic from midpoint to midpoint shares its end tangents with
    // both neighbours. The clockwise sweep keeps the water on the left.
    function roundedBank(index, plantsOnly) {
        const rays = [[16,0],[8,10],[-8,10],[-16,0],[-8,-10],[8,-10]];
        const start = Math.floor(index / 10), span = (index >> 1) % 5 + 1;
        const [ax, ay] = rays[start], [bx, by] = rays[(start + span) % 6];
        const x = w/2, y = h/2;
        if (span !== 3 && !plantsOnly) {
            // Cover the former tip with turf or shallows. Feather the
            // outside of the patch into the terrain under the new bank.
            const tip = new Path2D();
            tip.moveTo(x+ax, y+ay);
            tip.quadraticCurveTo(x, y, x+bx, y+by);
            // Ease the outer patch around the old corner too, so its turf
            // colour cannot leave a sharp V beyond the new waterline.
            tip.lineTo(x + bx * .26, y + by * .26);
            tip.quadraticCurveTo(x, y, x + ax * .26, y + ay * .26);
            tip.closePath();
            const paint = span < 3 ? "#749b48" : "#228a9d";
            for (let step = 6; step >= 1; --step)
                fill(paint, tip, paint + (step > 3 ? "24" : "53"), 1.85 + .65 * step);
            fill(paint, tip, paint, 1.9);
        }
        return (t, distance) => {
            const a = .5 - t, b = .5 + t;
            const dx = b*bx - a*ax, dy = b*by - a*ay;
            const normal = distance / Math.hypot(dx, dy);
            return [x + a*a*ax + b*b*bx + dy*normal,
                    y + a*a*ay + b*b*by - dx*normal];
        };
    }
    // plantsOnly: the high level paints water and bank itself (splendour.js).
    function shore(index, rounded = false, plantsOnly = false) {
        const kind = rounded ? (index % 2 ? 3 : 0) + Math.floor(index / 2) % 3 : index % 6;
        const edge = Math.floor(index / 6) % 6;
        const [dx, dy] = [[32, 0], [16, 20], [-16, 20]][edge >> 1];
        const normal = (edge % 2 ? 1 : -1) / Math.hypot(dx, dy);
        // Positive distances point into the water. Keep leaves upright even
        // on diagonal banks, while ripple patches remain horizontal.
        const at = rounded ? roundedBank(index, plantsOnly) : (t, distance) => [w/2 + dx*t - dy*normal*distance,
                                    h/2 + dy*t + dx*normal*distance];
        let seed = 89491 + 57313 * index;
        function random() {
            seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
            return seed / 4294967296;
        }
        if (!plantsOnly) {
        const bank = [];
        for (let i = 0; i <= 24; i++) {
            const offset = i === 0 || i === 24 ? 0 : Math.sin(i*.65 + index)*.32 + random()*.45 - .22;
            bank.push(...at(i / 24 - .5, offset));
        }
        line("#318d8f35", 5.1, ...bank);
        line("#88d9c03d", 3.7, ...bank);
        line("#41683b99", 1.9, ...bank);
        line("#ad96559a", 1.05, ...bank);
        for (let i = 0; i < 3; i++) {
            const start = 2 * (i*7 + Math.floor(random()*4));
            line("#e1ca8577", .68, ...bank.slice(start, start + 8));
        }
        for (let i = 0; i < 18; i++) {
            const t = random() * .92 - .46;
            const [x, y] = at(t, -.6 - random() * .85);
            oval(i%2 ? "#658634be" : "#97b947c9", x, y, .44 + random()*.49, .34);
            if (i % 4 === 1) {
                const [u,v] = at(t, -.28);
                oval("#927655a5",u,v,.54,.2,.12);
                line("#ead39b99",.2,u-.34,v-.06,u+.16,v-.13);
            }
            if (i % 3 === 0) {
                const [u,v] = at(t * .78, 1.15 + random() * 1.18);
                oval("#a0f5e7b8", u,v, .44 + random()*.77, .16);
                line("#4aa99c75",.22,u-.4,v+.52,u+.18,v+.61,u+.74,v+.54);
            }
        }
        }
        if (kind <= 2) {
            const [x,y] = at([-.21,.18,0][kind], .62);
            oval("#16464488", x+.6, y+.15, 3.2, .92);
            oval("#27796b68",x+.44,y+.73,2.38,.51);
            for (let i = 0; i < 12; i++) {
                const root = x + random() * 3.7 - 1.85;
                const lean = (random()-.5)*5.2;
                const tip = y - 2 - random() * (kind === 2 ? 1.7 : 3.75);
                line("#224f2f", .79, root,y, root+lean*.32,y-1.9, root+lean,tip);
                line(i%2 ? "#a5c63d" : "#759b2b", .44, root-.13,y-.25, root+lean*.32-.1,y-2, root+lean,tip);
            }
            if (kind !== 2) for (const side of [-1,1]) {
                const a = x+side*.83, b = a+side*.6, tip = y - (side === 1 ? 6.5 : 5.6);
                line("#547321", .42, a,y, b,tip);
                line("#613719", .91, b,tip+.6, b+.14*side,tip-.98);
                line("#db8840", .46, b-.15,tip+.35, b+.14*side-.15,tip-.81);
                line("#edd4a273",.23,b+.14*side,tip-.9,b+.24*side,tip-1.21);
            }
            oval("#caf3d8b0", x, y+.45, 2.15, .16);
        } else if (kind === 3) {
            for (const [t,d,r] of [[-.12,4.3,1.6],[.02,5.5,1.27],[.1,3.25,1.7]]) {
                const [x,y] = at(t,d);
                oval("#09544d", x+.18,y+.32,r,r*.63);
                oval("#639c32", x,y,r,r*.61,0,"#255f36");
                shape("#286b5278",`M${x} ${y}L${x+r*.93} ${y-.4}L${x+r*.92} ${y+.24}Z`);
                line("#b8d566",.28,x-r*.6,y-.24,x-.15,y-.44);
                if (d === 4.3) {
                    for (const a of [-.84,0,.84])
                        oval("#ffefe1",x+a*.55,y-.72,.39,.74,-a);
                    oval("#ffc539",x,y-.48,.43,.32);
                    oval("#fff7ae",x-.12,y-.55,.14,.14);
                }
            }
        }
    }
    function foothills(index) {
        // Along the edge: flecks of mixed soil, low moss and scree. Across
        // it: blend at full strength over the seam, fading into each face.
        const pair = index >> 2;
        const [a,b] = [[0,1],[0,2],[1,2],[0,3],[1,3],[2,3]][pair];
        const paints = ["#709747","#dcaf6b","#808c91","#e2edf0"];
        const soil = ["#bca65c","#819068","#aa987e","#aec3ac","#dfd5bb","#b9c8ce"][pair];
        let seed = 73657 + index * 7543;
        const rand = () => ((seed = (Math.imul(seed,1664525)+1013904223) >>> 0) / 4294967296);
        const gradient = ctx.createLinearGradient(0,0,0,h);
        gradient.addColorStop(0,paints[a]+"00");
        gradient.addColorStop(.26,paints[a]+"65");
        gradient.addColorStop(.46,soil+"ea");
        gradient.addColorStop(.54,soil+"ea");
        gradient.addColorStop(.74,paints[b]+"65");
        gradient.addColorStop(1,paints[b]+"00");
        ctx.fillStyle = gradient;
        ctx.fillRect(0,0,w,h);
        for (let j=0; j<64; ++j) {
            const x=rand()*w, y=h/2+(rand()+rand()-1)*7;
            oval((y < h/2 ? paints[a] : paints[b])+"5a", x,y,.4+rand()*2.2,.2+rand()*.6,rand()-.5);
        }
        for (let j=0; j<18; ++j) {
            const x=rand()*w, y=h/2+(rand()+rand()-1)*9, r=.23+rand()*.68;
            if (a===0 && y<h/2+1) {
                line("#42643fbc", .38,x-r,y-r,x,y,x+r*.4,y-1.55*r);
                line("#b3c46cd8", .29,x,y,x+.8*r,y-r);
            } else {
                oval("#504a3a6c",x,y,r,r*.68,.15);
                oval(b===3 ? "#f2f6f3d6" : b===1 ? "#efd28fc2" : "#b5b4a4bd",
                    x-.09,y-.18,r*.83,r*.46,-.17);
            }
        }
        const ends = ctx.createLinearGradient(0,0,w,0);
        ends.addColorStop(0,"transparent");
        ends.addColorStop(.15,"black");
        ends.addColorStop(.85,"black");
        ends.addColorStop(1,"transparent");
        ctx.globalCompositeOperation = "destination-in";
        ctx.fillStyle = ends;
        ctx.fillRect(0,0,w,h);
    }
    if (id <= -400) shore(-400-id, true, true);
    else if (id <= -300) shore(-300-id, true);
    else if (id <= -200) foothills(-200-id);
    else if (id <= -100) shore(-100-id);
    else if (id === -1) {
        const gradient = ctx.createRadialGradient(0, 0, 0, 0, 0, 1);
        gradient.addColorStop(0, "#20332a9c");
        gradient.addColorStop(.45, "#2639318c");
        gradient.addColorStop(.72, "#293c3264");
        gradient.addColorStop(1, "#293c3200");
        ctx.translate(w/2, h/2);
        ctx.scale(w/2, h/2);
        oval(gradient, 0, 0, 1, 1);
    }
    else if (id === 144 || id === 145) {
        // Trampled turf, survey stakes and crossed measuring slats.
        const dust = ctx.createRadialGradient(7,7,1,7,7,7);
        dust.addColorStop(0,"#946232dc");
        dust.addColorStop(1,"#d59b4a00");
        oval(dust,7.5,7,7.45,4.1);
        for (let i=0; i<28; i++)
            oval(i%3 ? "#edc8829c" : "#72411c92", 1.2+i*17%13, 5+i*11%6, .29,.15);
        if (id === 145) {
            oval("#4c362666",8.1,8.65,5.7,1.7);
            shape("#846c53","M2 6L8 4 13 6V8L8 10 2 8Z","#584731");
            shape("#c8bdae","M2 6L8 3 13 5.6 8 8Z","#635643");
            line("#ffe4b2",.52,2.4,6,8,8,12.6,5.9);
            line("#504941",.42,8,8.3,8,9.6);
            line("#887d73",.25,6.1,6.48,7.26,5.83,8.1,5.98,9.17,5.1);
        } else {
            for (const flip of [1,-1]) {
                ctx.save();
                ctx.translate(7.5,6.6);
                ctx.scale(flip,1);
                line("#43291080",2,-5.4,-1.45,5.3,3);
                line(bark,1.64,-5.4,-2.2,5.3,2.3);
                line(wood,1.2,-5.4,-2.25,5.3,2.25);
                line(gold,.53,-5.4,-2.5,5.3,2);
                line("#6d431f",.2,-2.45,-1.04,.6,.21,3.65,1.48);
                line("#613918",1.3,-5.3,-1.6,-5.3,-3.8);
                line("#d6954b",.65,-5.45,-1.85,-5.45,-3.8);
                oval(sun,-5.3,-3.8,.66,.34);
                line("#fff0b9",.38,-4.15,-2,-4.5,-1.35);
                ctx.restore();
            }
            oval(bark,7.5,6.3,.7,.54);
            oval("#eed6a3",7.44,6.1,.41,.28);
        }
        for (const x of [1.3,3.1,11.7,13.2]) {
            line("#436826",.43,x,9.4,x-.86,8.35);
            line("#b5cb58",.37,x,9.4,x+.53,8);
        }
    }
    else if (id === 74) cross();
    else if (id === 75) stump(4, 4);
    else if (id === 78 || id === 79) bones();
    else if (id <= 84) dryPlant();
    else if (id <= 94) log();
    else if (id >= 600 && id < 612) log(id < 606 ? 86 : 91, 1 + (id - 600) % 6);
    else if (id >= 612 && id < 618) log(91, 1 + id - 612, true);
    else if (id === 618) stump(8, 34);
    else if (id >= 620 && id < 624) log(90 + id - 620, 0, true);
    else if (id >= 630 && id < 638) sandstone(id - 630);
    else if (id === 638 || id === 639) largeRock(id === 639);
    else if (id >= 104 && id <= 112) sign();
    else field();

    return canvas;
}

export function shorePlants(index, density) {
    return landscapeCanvas(-400 - index, 38, 42, null, null, density);
}

export function landscapePixels(id, w, h, forest, birch) {
    const canvas = landscapeCanvas(id, w, h, forest, birch);
    const pixels = canvas.getContext("2d").getImageData(0, 0, canvas.width, canvas.height).data;
    for (let i = 0; i < pixels.length; i += 4) {
        const red = pixels[i];
        pixels[i] = pixels[i + 2];
        pixels[i + 2] = red;
    }
    return new Uint8Array(pixels.buffer);
}
