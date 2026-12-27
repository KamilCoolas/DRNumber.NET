from playwright.sync_api import sync_playwright
from pathlib import Path
import shutil
with sync_playwright() as runtime:
    browser=runtime.chromium.launch(executable_path=shutil.which("chromium"))
    for width in (390,1400):
        p=browser.new_page(viewport={'width':width,'height':900})
        errors=[]
        p.on('pageerror',lambda e:errors.append(str(e)))
        p.goto(Path('DRNumber-benchmark.html').resolve().as_uri())
        assert p.locator('tbody tr').count()==6
        p.locator('select').first.select_option('binary64')
        p.locator('select').nth(1).select_option('input')
        assert '50,208%' in p.inner_text('tbody')
        p.locator('button').nth(1).click()
        p.locator('select').nth(2).select_option('18')
        assert p.locator('tbody tr').count()==4
        p.locator('button').nth(2).click()
        assert '92,2843' in p.inner_text('tbody')
        for panel in ['geometry','competitive','application']:
            p.locator('select').first.select_option(panel)
            assert p.locator('tbody tr').count()>0
            assert p.evaluate('document.body.scrollWidth <= innerWidth')
        assert not errors,errors
        print(width,'ok')
    browser.close()
