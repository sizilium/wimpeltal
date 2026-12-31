// A paused game draws the same picture over and over. Once a whole second of
// frames was identical, down to the last WebGL call and byte, look again only
// a few times per second. A call into the game or a new size draws a frame at
// once, and the first different frame brings the full rate back.
const settle = 1000;
export const stillInterval = 250;

export class StillPicture {
    asleep = false;
    paused = false;
    #gl;
    #resume;
    #since = 0;
    #sum = 0;
    #previous;
    #ids = new WeakMap();
    #lastId = 0;
    #number = new Float64Array(1);
    #words = new Uint32Array(this.#number.buffer);

    constructor(gl, resume) {
        this.#gl = gl;
        this.#resume = resume;
    }

    begin() { this.#sum = 0; }

    // After each drawn frame. `paused`: nothing but the player changes the game.
    end(now, paused) {
        if (paused !== this.paused) {
            this.#watch(paused);
            this.#previous = undefined;
            this.#since = now;
        } else if (paused && this.#sum !== this.#previous) {
            this.#previous = this.#sum;
            this.#since = now;
        }
        this.asleep = paused && now - this.#since >= settle;
    }

    wake() {
        if (!this.asleep) return;
        this.asleep = false;
        this.#resume();
    }

    #mix(word) { this.#sum = Math.imul(this.#sum ^ word, 0x01000193) + 1 | 0; }

    #add(value) {
        if (typeof value === "object" && value !== null) {
            if (!this.#ids.has(value)) this.#ids.set(value, ++this.#lastId);
            this.#mix(this.#ids.get(value));
        } else {
            this.#number[0] = Number(value);
            this.#mix(this.#words[0]);
            this.#mix(this.#words[1]);
        }
    }

    // Shadow the methods of this one context, only while the game is paused:
    // so no effect, present or future, can be forgotten.
    #watch(on) {
        this.paused = on;
        const gl = this.#gl, prototype = Object.getPrototypeOf(gl);
        Object.entries(Object.getOwnPropertyDescriptors(prototype)).forEach(([name, { value: method }], index) => {
            if (typeof method !== "function" || name === "constructor") return;
            if (!on) return delete gl[name];
            gl[name] = (...args) => {
                this.#mix(index);
                for (const value of args) {
                    if (!ArrayBuffer.isView(value)) { this.#add(value); continue; }
                    // Instances: bufferData(target, bytes, usage, first, length)
                    const length = name === "bufferData" && args[4] || value.byteLength;
                    if (value.byteOffset % 4 || length % 4) this.#mix(++this.#lastId);
                    else for (const word of new Uint32Array(value.buffer, value.byteOffset, length / 4)) this.#mix(word);
                }
                return method.apply(gl, args);
            };
        });
    }
}
