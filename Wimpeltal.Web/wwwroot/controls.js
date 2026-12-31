// Rasterize once at atlas creation. Logical dimensions and hit targets stay in sync.
export function controlPixels(w, h, icon, color, phase) {
    const sheet = document.createElement("canvas");
    sheet.width = w * 4;
    sheet.height = h * 4;
    const ctx = sheet.getContext("2d");
    const rounded = (x,y,width,height,r) => {
        if (ctx.roundRect) return ctx.roundRect(x,y,width,height,r);
        ctx.moveTo(x+r,y);
        ctx.arcTo(x+width,y,x+width,y+height,r);
        ctx.arcTo(x+width,y+height,x,y+height,r);
        ctx.arcTo(x,y+height,x,y,r);
        ctx.arcTo(x,y,x+width,y,r);
        ctx.closePath();
    };
    ctx.scale(4, 4);
    const gradient = (a, b) => {
        const g = ctx.createLinearGradient(0, 0, 0, h);
        g.addColorStop(0, a);
        g.addColorStop(1, b);
        return g;
    };
    const ink = "#" + color.toString(16).padStart(6, "0");
    ctx.fillStyle = gradient("#425b4c", "#23392f");
    ctx.fillRect(0, 0, w, h);
    if (icon === "portrait") {
        ctx.beginPath();
        ctx.ellipse(16, 30, 14, 19, 0, 0, 2 * Math.PI);
        ctx.fillStyle = gradient("#12271f", "#58725d");
        ctx.fill();
        ctx.strokeStyle = "#b99c68";
        ctx.lineWidth = .55;
        ctx.stroke();
        if (color >= 0) {
            ctx.fillStyle = ink;
            ctx.beginPath();
            rounded(10, 52, 12, 3, 1.5);
            ctx.fill();
        }
    } else if (icon === "star") {
        ctx.clearRect(0, 0, w, h);
        ctx.translate(25, 7);
        ctx.rotate(phase * Math.PI / 8);
        ctx.fillStyle = "#162a22";
        ctx.beginPath();
        ctx.arc(0, 0, 6.5, 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = "#ffdf8e";
        ctx.beginPath();
        for (let i = 0; i < 10; i++) {
            const r = i % 2 ? 2.6 : 6;
            ctx.lineTo(r * Math.cos(i * Math.PI / 5), r * Math.sin(i * Math.PI / 5));
        }
        ctx.fill();
    } else {
        if (w >= 12) {
            ctx.beginPath();
            rounded(1, 1, w - 2, h - 2, 2.6);
            ctx.fillStyle = gradient("#12271e", "#223d32");
            ctx.fill();
            ctx.lineWidth = .65;
            ctx.strokeStyle = gradient("#f2ce8a", "#a77d48");
            ctx.stroke();
        }
        ctx.translate(w / 2, h / 2);
        const paths = {
            check: "M-4 0 L-1.3 2.7 L4 -3", cross: "M-3 -3 L3 3 M3 -3 L-3 3",
            plus: "M-3.4 0 H3.4 M0 -3.4 V3.4", minus: "M-3.4 0 H3.4",
            up: "M-3 1.5 L0 -1.5 L3 1.5", down: "M-3 -1.5 L0 1.5 L3 -1.5",
            grid: "M-3 -1 H3 M-3 1 H3 M-1 -3 V3 M1 -3 V3"
        };
        if (paths[icon]) {
            const path = new Path2D(paths[icon]);
            ctx.lineCap = ctx.lineJoin = "round";
            ctx.strokeStyle = "#091e17";
            ctx.lineWidth = icon === "grid" ? 1.5 : 3;
            ctx.stroke(path);
            ctx.lineWidth -= .85;
            ctx.strokeStyle = icon === "cross" ? "#fa7048" : ink;
            ctx.stroke(path);
        }
    }
    const pixels = ctx.getImageData(0, 0, sheet.width, sheet.height).data;
    sheet.width = sheet.height = 0;
    for (let i = 0; i < pixels.length; i += 4) {
        const red = pixels[i];
        pixels[i] = pixels[i+2];
        pixels[i+2] = red;
    }
    return new Uint8Array(pixels.buffer);
}
