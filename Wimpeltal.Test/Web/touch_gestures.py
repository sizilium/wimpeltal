def make_swipe(page, cdp):
    def swipe(x,y,dx,dy,pinch=False,hold=0):
        # Chrome injects a device gesture. Firefox and WebKit Playwright exposes taps only,
        # so supply the same sequence of contact positions to its DOM handlers.
        points = []
        for step in range(7):
            fingers = [{"x":int(x+dx*step/6),"y":int(y+dy*step/6),"id":1}]
            if pinch:
                fingers.append({"x":int(x+65-dx*step/6),"y":int(y-dy*step/6),"id":2})
            points.append(fingers)
        for i,fingers in enumerate(points+[[]]):
            event = "touchStart" if not i else "touchMove" if fingers else "touchEnd"
            if cdp:
                cdp.send("Input.dispatchTouchEvent",{"type":event,"touchPoints":fingers})
            else:
                page.evaluate("""([type,points])=>{
                    const list=points.map(p=>({clientX:p.x,clientY:p.y,identifier:p.id}));
                    if(type==='touchStart') window.hit=document.elementFromPoint(points[0].x,points[0].y);
                    const e=new Event(type.toLowerCase(), {bubbles:true,cancelable:true});
                    Object.assign(e,{touches:list,changedTouches:points.length?list:window.lastTouches});
                    window.hit.dispatchEvent(e);
                    window.lastTouches=list;
                }""",[event,fingers])
            page.wait_for_timeout(hold if hold and not i else 22)
        page.wait_for_timeout(420)
    return swipe
