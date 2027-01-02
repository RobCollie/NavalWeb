"""Plays the published site in Chrome. Usage: play.py <site folder> <screenshot folder>"""
import pathlib, re, subprocess, sys, time
from playwright.sync_api import sync_playwright

site, shots = sys.argv[1], pathlib.Path(sys.argv[2])
shots.mkdir(parents=True, exist_ok=True)
server = subprocess.Popen([sys.executable, "-m", "http.server", "8123", "--bind", "127.0.0.1", "-d", site], stderr=subprocess.DEVNULL)
time.sleep(1)
errors = []
COUNT = """async () => { const p = CanvasRenderingContext2D.prototype, f = p.putImageData; let n = 0;
  p.putImageData = function (...a) { n++; return f.apply(this, a); };
  await new Promise(r => setTimeout(r, 3000)); p.putImageData = f; return n / 3; }"""
try:
    with sync_playwright() as p:
        browser = p.chromium.launch(channel="chrome")
        page = browser.new_page(viewport={"width": 1440, "height": 960})
        page.on("console", lambda m: errors.append(m.text) if m.type == "error" else None)
        page.on("pageerror", lambda e: errors.append(str(e)))
        started = time.time()
        page.goto("http://127.0.0.1:8123/")
        page.wait_for_selector("#order", timeout=60000)
        print(f"ready in {time.time() - started:.1f} s")

        def order(text):
            page.fill("#order", text)
            page.press("#order", "Enter")

        def log():
            return page.locator("#log p").all_inner_texts()

        def shot(name):
            page.screenshot(path=shots / f"{name}.png")

        time.sleep(2)
        shot("harbour")
        for w, h in ((1920, 1080), (1280, 720)):
            page.set_viewport_size({"width": w, "height": h})
            time.sleep(0.7)
            shot(f"harbour-{w}")
            fits = page.evaluate("""() => { const c = document.getElementById("view").getBoundingClientRect();
              return [c.width >= innerWidth, c.height >= innerHeight, document.documentElement.scrollHeight <= innerHeight]; }""")
            assert all(fits), (w, h, fits)
            market = page.evaluate("(() => { const p = document.querySelector('.paper'); return [p.scrollHeight, p.clientHeight]; })()")
            assert market[0] <= market[1], ("the market does not fit", w, h, market)
        page.get_by_role("button", name="Shipyard").click()
        time.sleep(0.4)
        shot("yard")
        yard = page.evaluate("(() => { const p = document.querySelector('.paper'); return [p.scrollHeight, p.clientHeight]; })()")
        assert yard[0] <= yard[1], ("the yard does not fit", yard)
        page.get_by_role("button", name="market").click()
        print("frames per second in harbour", page.evaluate(COUNT))
        order("buy 5 grain")
        order("leave harbour")
        time.sleep(6)
        shot("leaving")
        order("ahead full")
        order("time 4")
        course = 60
        for _ in range(90):
            if page.locator(".paper", has_text="Nothing in sight").count() == 0:
                break
            if any(word in log()[-1] for word in ("stopped", " ahead, ", "Aground")):
                course = (course + 70) % 360
                order(f"course {course:03}")
                order("ahead full")
                order("time 4")
            time.sleep(1)
        print("frames per second at sea", page.evaluate(COUNT))
        order("time 1")
        order("action stations")
        fire = page.locator(".quick button", has_text="fire all")
        if fire.count():
            fire.first.click()
            time.sleep(0.5)
            print("guns:", page.locator(".gun").all_inner_texts())
            assert page.locator(".aim[aria-pressed=true]").count() == 2, "the switches do not show the target"
            time.sleep(4)
            shot("firing")
            page.locator(".aim[aria-pressed=true]").first.click()
            time.sleep(0.5)
            assert page.locator(".aim[aria-pressed=true]").count() <= 1, "the switch did not release the gun"
        shot("sea")
        page.fill("#order", "")
        page.locator("#order").press_sequentially("fire")
        time.sleep(0.4)
        shot("suggestions")
        print("offers", page.locator("#offers li").all_inner_texts())
        if page.locator("#offers li").count():
            page.keyboard.press("ArrowDown")
            page.keyboard.press("ArrowDown")
            page.keyboard.press("ArrowUp")
            page.keyboard.press("Tab")
            time.sleep(0.2)
            filled = page.input_value("#order")
            print("Tab filled in", filled)
            assert re.fullmatch(r"fire \w+ \w+", filled), filled
            assert page.evaluate("document.activeElement.id") == "order", "Tab left the order line"
            page.keyboard.press("Enter")
            time.sleep(0.3)
            assert any(filled in line for line in log()), "the order was not sent"
        page.fill("#order", "")
        page.keyboard.press("ArrowUp")
        time.sleep(0.2)
        print("history", page.input_value("#order"))
        page.fill("#order", "")
        # The course being typed shows on the chart, at every scale.
        page.locator("#order").press_sequentially("plot 045")
        time.sleep(0.4)
        shot("plot-1")
        page.locator("#order").press_sequentially(" 3000 100")
        page.keyboard.press("Escape")
        x, y = map(int, page.get_attribute("#view", "data-ship").split(","))
        page.mouse.move(640, 200)
        page.mouse.wheel(0, 100)
        time.sleep(0.5)
        shot("plot-2")
        page.get_by_role("button", name="Zoom out").click()
        page.get_by_role("button", name="Zoom out").click()
        time.sleep(0.5)
        shot("plot-3")
        assert page.get_by_role("button", name="Zoom out").is_disabled(), "the wheel or the buttons did not zoom"
        print("frames per second zoomed out", page.evaluate(COUNT))
        page.mouse.move(640, 200)
        for _ in range(3):
            page.mouse.wheel(0, -100)
            time.sleep(0.1)
        time.sleep(0.6)  # The buttons refresh four times a second.
        assert page.get_by_role("button", name="Zoom in").is_disabled(), "the wheel did not zoom in"
        page.fill("#order", "")
        # Press on our ship, drag and let go.
        time.sleep(0.6)
        x, y = map(int, page.get_attribute("#view", "data-ship").split(","))
        page.mouse.move(x, y)
        time.sleep(0.2)
        assert page.evaluate("document.getElementById('view').style.cursor") == "grab", "no grip on the ship"
        page.mouse.down()
        time.sleep(0.15)
        page.mouse.move(x - 60, y - 60, steps=4)
        page.mouse.move(x - 130, y - 20, steps=4)
        time.sleep(0.3)
        shot("aiming")
        page.mouse.up()
        time.sleep(0.5)
        assert "No target there" in log()[-1] or any("fire all" in line for line in log()[-4:]), log()[-4:]
        page.set_viewport_size({"width": 1920, "height": 1080})
        time.sleep(0.7)
        shot("sea-1920")
        level = page.evaluate("""() => { const b = s => document.querySelector(s).getBoundingClientRect();
          return [b("#log").top - b(".status").top, b("form").bottom - b(".status").bottom, b(".status").left - b(".quick").right]; }""")
        assert abs(level[0]) < 2 and abs(level[1]) < 4 and level[2] > 0, ("the panels do not line up", level)
        order("ship")
        time.sleep(0.5)
        shot("ship-1920")
        order("chart")
        time.sleep(0.5)
        bar = page.evaluate("""() => { const q = document.querySelector('.quick').getBoundingClientRect(); return [q.right, innerWidth]; }""")
        assert bar[0] <= bar[1], ("the buttons run off the page", bar)
        print("frames per second at 1920 by 1080", page.evaluate(COUNT))
        page.set_viewport_size({"width": 390, "height": 844})
        time.sleep(0.5)
        page.screenshot(path=shots / "phone.png", full_page=True)
        paper = page.evaluate("(() => { const p = document.querySelector('.paper'); return [p.scrollWidth, p.clientWidth]; })()")
        assert paper[0] <= paper[1], ("the contacts table does not fit a phone", paper)
        print("phone page width", page.evaluate("document.documentElement.scrollWidth"))
        lines = log()
        print("\n".join(lines))
        page.reload()
        page.wait_for_selector("#order", timeout=60000)
        time.sleep(1)
        assert any("Welcome back" in line for line in log()), "the save did not load"
        assert any("Cast off" in line for line in lines), "never left harbour"
        # A ship with everything the yard can build, from a prepared save.
        page.evaluate("""() => { const k = "navalweb.save", s = JSON.parse(localStorage.getItem(k));
          s.Built = ["fore gun", "aft gun", "castle", "bunk room"]; s.Sections = []; s.Money = 500; localStorage.setItem(k, JSON.stringify(s)); }""")
        page.set_viewport_size({"width": 1920, "height": 1080})
        page.reload()
        page.wait_for_selector("#order", timeout=60000)
        time.sleep(1)
        shot("grown-harbour")
        order("leave harbour")
        order("ship")
        time.sleep(1.5)
        shot("grown-sea")
        page.mouse.move(960, 900)
        page.mouse.down()
        page.mouse.move(1160, 900, steps=5)
        time.sleep(0.2)
        page.mouse.up()
        time.sleep(0.3)
        shot("grown-slid")
        print("frames per second, grown ship", page.evaluate(COUNT))
        page.get_by_role("button", name="restart").click()
        page.get_by_role("button", name="keep sailing").click()
        assert any("Cast off" in line for line in log()), "keeping on sailing lost the game"
        page.get_by_role("button", name="restart").click()
        shot("restart")
        page.get_by_role("button", name="restart").click()
        time.sleep(0.5)
        assert not any("Cast off" in line for line in log()) and "crew of ten" in log()[0], log()[:3]
        assert not errors, errors
        browser.close()
finally:
    server.kill()
    print("errors:", errors)
