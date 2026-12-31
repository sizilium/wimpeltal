"""Render the game's actual one-shot sources on an offline Web Audio bus."""
import base64
from pathlib import Path
import sys
import wave
from playwright.sync_api import sync_playwright
import harness


def run(browser, url, out, name):
    page = browser.new_page()
    page.goto(url + "garrison.css")
    result = page.evaluate("""async () => {
        const {playArrow, arrowPCM} = await import('./arrow-sound.js');
        const rate = 32000, length = rate * 4;
        const audio = new OfflineAudioContext(2, length, rate);
        const bus = audio.createGain();
        bus.connect(audio.destination);
        const voices = new Set();
        let at = 0;
        const clock = {
            state: 'running',
            get currentTime(){return at},
            createGain:()=>audio.createGain(),
            createBuffer:(...args)=>audio.createBuffer(...args),
            createStereoPanner:()=>audio.createStereoPanner(),
            createBufferSource(){
                const node = audio.createBufferSource();
                const start = node.start.bind(node);
                node.start=()=>start(at);
                return node;
            }
        };
        function check(ok, why) { if(!ok) throw new Error(why); }
        Math.random = () => .5;
        for (const fire of [false,true]) {
            for (const stage of [0,1,2,3]) {
                const pan = stage===3 ? .38 : -.38;
                at = (fire ? 2.1 : .1) + [0,12,21,45][stage]/50;
                playArrow(clock,bus,voices,stage,fire,1,pan,stage===2 ? .38 : pan,false);
                const variants = [0,1,2].map(v=>arrowPCM(stage,fire,v));
                check(variants.every(v=>v.every(Number.isFinite)), 'bad sample');
                check(variants[0][512] !== variants[1][512], 'no variation');
            }
        }
        clock.state = 'suspended';
        playArrow(clock,bus,voices,1,true,1,0,0,false);
        clock.state = 'running';
        playArrow(clock,bus,voices,1,false,0,0,0,false);
        check(voices.size === 8, 'paused or silent sound');
        const muted = audio.createGain();
        muted.gain.value = 0;
        muted.connect(audio.destination);
        const quick = new Set();
        playArrow(clock,muted,quick,1,true,1,0,0,true);
        check([...quick][0].playbackRate.value > 1.2,'fast forward');
        const mix = await audio.startRendering();
        const channels = [mix.getChannelData(0),mix.getChannelData(1)];
        const rms = (ch,start,end) => {
            const data=channels[ch].subarray(Math.round(start*rate),Math.round(end*rate));
            return Math.sqrt(data.reduce((a,b)=>a+b*b,0)/data.length);
        };
        for(const t of [0,2]){
            check(rms(0,t+.34,t+.4)>rms(1,t+.34,t+.4), 'release pan');
            check(rms(1,t+1,t+1.1)>rms(0,t+1,t+1.1), 'impact pan');
            check(rms(0,t+1.89,t+1.98)===0,'tail did not end');
        }
        check(rms(0,3.4,3.6)>rms(0,1.4,1.6)+.001,'missing ember tail');
        const pcm = new Int16Array(length*2);
        let peak=0;
        for(let i=0; i<length; i++) for(let ch=0;ch<2;ch++){
            const v=channels[ch][i];
            peak=Math.max(peak,Math.abs(v));
            pcm[2*i+ch]=Math.round(v*32767);
        }
        check(peak<1 && peak>.2,'peak '+peak);
        const bytes=new Uint8Array(pcm.buffer);
        let raw='';
        for(let i=0;i<bytes.length;i+=4096) raw+=String.fromCharCode(...bytes.subarray(i,i+4096));
        return {peak, data:btoa(raw)};
    }""")
    with wave.open(str(out / (name + "-arrows.wav")), "wb") as wav:
        wav.setparams((2, 2, 32000, 0, "NONE", ""))
        wav.writeframes(base64.b64decode(result["data"]))
    print(name, "arrow effects passed, peak", result["peak"])
    page.close()


if __name__ == "__main__":
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as p, harness.serve(Path(__file__).resolve().parents[2] / "Wimpeltal.Web/wwwroot") as url:
        for name in harness.browsers(sys.argv[2:]):
            with harness.browser(p, name) as browser:
                run(browser, url, out, name)
