// Drawing primitives shared by the work animations (work-*.js). Only
// helpers whose code and output were identical in every user live here.
// A helper that strokes with a module's own ink colour stays in that module.

// Smoothstep from 0 to 1, clamped outside [0, 1].
export function smoothstep(t) {
    t = Math.max(0, Math.min(1, t));
    return t * t * (3 - 2 * t);
}

// One straight line from (x, y) to (endX, endY). Replaces the current path.
export function segment(ctx, x, y, endX, endY, color, width) {
    ctx.beginPath();
    ctx.moveTo(x, y);
    ctx.lineTo(endX, endY);
    ctx.strokeStyle = color;
    ctx.lineWidth = width;
    ctx.stroke();
}

// Strokes a prepared Path2D. The current path stays as it is.
export function strokePath(ctx, path, color, width) {
    ctx.strokeStyle = color;
    ctx.lineWidth = width;
    ctx.stroke(path);
}

// A filled ellipse without outline. Replaces the current path.
export function fillEllipse(ctx, x, y, rx, ry, color) {
    ctx.beginPath();
    ctx.ellipse(x, y, rx, ry, 0, 0, 2 * Math.PI);
    ctx.fillStyle = color;
    ctx.fill();
}
