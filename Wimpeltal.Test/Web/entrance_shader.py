"""Project entrances in WebGL2 and check the atlas bounds while doors swing."""

from pathlib import Path
import re
import subprocess
from playwright.sync_api import sync_playwright

root = Path(__file__).resolve().parents[2] / "Wimpeltal.Web/wwwroot"
rows = subprocess.check_output(["node", "--input-type=module", "-e",
                                "import {wardrobeRows} from './knight-kit.js'; console.log(wardrobeRows)"],
                               cwd=root, text=True).strip()
source = (root / "wimpeltal.js").read_text(encoding="utf8").replace("${wardrobeRows}", rows)
motion = (root / "landmarks.js").read_text(encoding="utf8").split("const landmarkMotion = `")[1].split("`")[0]
source = source.replace("${landmarkMotion}", motion)
rocks = (root / "massif.js").read_text(encoding="utf8").split("const rockMix = `")[1].split("`")[0]
source = source.replace("${rockMix}", rocks)
shaders = [re.search(rf"const {name} = `(.*?)`;", source, re.S)[1] for name in ("vertex", "fragment")]


def check(browser):
    page = browser.new_page()
    result = page.evaluate("""([vertex, fragment]) => {
        const gl = document.createElement("canvas").getContext("webgl2");
        const program = gl.createProgram();
        for (const [kind, source] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
            const shader = gl.createShader(kind);
            gl.shaderSource(shader, source);
            gl.compileShader(shader);
            if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw Error(gl.getShaderInfoLog(shader));
            gl.attachShader(program, shader);
        }
        gl.transformFeedbackVaryings(program, ["gl_Position", "bounds"], gl.SEPARATE_ATTRIBS);
        gl.linkProgram(program);
        if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw Error(gl.getProgramInfoLog(program));
        gl.useProgram(program);
        gl.uniform2f(gl.getUniformLocation(program, "resolution"), 100, 100);
        gl.uniform2f(gl.getUniformLocation(program, "atlasSize"), 512, 512);
        // BrowserLayer pads the display rectangle, but keeps the source dimensions.
        gl.vertexAttrib4f(0, 0, 0, 40, 45);
        gl.vertexAttrib4f(1, 0, 0, 0, 0);
        gl.vertexAttrib4f(2, 32, 41, .2, 8.25);
        const buffer = gl.createBuffer();
        gl.bindBuffer(gl.TRANSFORM_FEEDBACK_BUFFER, buffer);
        gl.bufferData(gl.TRANSFORM_FEEDBACK_BUFFER, 64, gl.DYNAMIC_READ);
        gl.bindBufferBase(gl.TRANSFORM_FEEDBACK_BUFFER, 0, buffer);
        const bounds = gl.createBuffer();
        gl.bindBuffer(gl.TRANSFORM_FEEDBACK_BUFFER, bounds);
        gl.bufferData(gl.TRANSFORM_FEEDBACK_BUFFER, 64, gl.DYNAMIC_READ);
        gl.bindBufferBase(gl.TRANSFORM_FEEDBACK_BUFFER, 1, bounds);
        gl.bindBuffer(gl.TRANSFORM_FEEDBACK_BUFFER, buffer);
        gl.enable(gl.RASTERIZER_DISCARD);
        let count = 0, peak = 0;
        for (let drop = 4; drop <= 36; drop += 4) {
            for (const [x,y] of [[-10,8], [1,5], [0,0], [13,9], [-5,5], [5,6]]) {
                gl.vertexAttrib4f(3, x, y, 128, drop);
                gl.beginTransformFeedback(gl.POINTS);
                gl.drawArrays(gl.POINTS, 0, 4);
                gl.endTransformFeedback();
                const out = new Float32Array(16);
                gl.getBufferSubData(gl.TRANSFORM_FEEDBACK_BUFFER, 0, out);
                for (let t = 0; t <= 1; t += .125) {
                    // Recover the transformed centreline of the original 16 x drop mask.
                    const u = (4 + 16*t) / 40, v = (4 + drop*t) / 45;
                    const pos = i => out[i] + (out[i+4]-out[i])*u + (out[i+8]-out[i])*v;
                    const X = (pos(0)+1)*50 - 4.49, Y = (1-pos(1))*50 - 4.49;
                    peak = Math.max(peak, Math.hypot(X - (x*(1-t)+16*t), Y - (y*(1-t)+drop*t)));
                    count++;
                }
            }
        }
        if (!(peak < .001)) throw Error("Road projection drift " + peak);
        // A 1x landmark used to include three adjacent cells as soon as a
        // visitor approached. The threshold is independent of slot density.
        gl.bindBuffer(gl.TRANSFORM_FEEDBACK_BUFFER, bounds);
        gl.vertexAttrib4f(1, 36, 90, 14, 3);
        for (const scale of [1, 2, 4]) {
            for (const opening of [0, .1, .5, 1]) for (const landmark of [false, true]) {
                gl.vertexAttrib4f(2, 68, 72, .2, landmark ? 35 + scale/8 :
                    opening ? 12 + scale/8 : scale === 4 ? 17 : scale === 2 ? 5 : 1);
                gl.vertexAttrib4f(3, 32, 70, 8, opening);
                gl.beginTransformFeedback(gl.POINTS);
                gl.drawArrays(gl.POINTS, 0, 4);
                gl.endTransformFeedback();
                const out = new Float32Array(16);
                gl.getBufferSubData(gl.TRANSFORM_FEEDBACK_BUFFER, 0, out);
                const box = [36, 90, 36 + 68*scale, 90 + 72*scale];
                if (out.some((v, i) => v*512 !== box[i%4]))
                    throw Error("Entrance bounds " + scale + "x at " + opening + ": " + out);
            }
        }
        return {count, peak, doors:24};
    }""", shaders)
    print(browser.browser_type.name, result)


with sync_playwright() as p:
    with p.chromium.launch(channel="chrome", args=["--enable-unsafe-swiftshader"]) as chrome:
        check(chrome)
    with p.firefox.launch(firefox_user_prefs={"webgl.force-enabled": True}) as firefox:
        check(firefox)
