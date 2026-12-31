const { chromium } = require('playwright-core');
const fs = require('fs'), os = require('os'), path = require('path');
(async () => {
    let browser;
    try {
        browser = await chromium.launch({ executablePath: path.join(os.homedir(), '.cache/ms-playwright/chromium-1248/chrome-linux64/chrome') });
        const page = await browser.newPage();
        const css = fs.readFileSync(path.join(__dirname, '../../Modules.Ui/wwwroot/portal.css'), 'utf8');
        const person = (avatar, id) => `<span class="person"><button type="button" class="person-name">${avatar}<span class="person-text" id="${id}">Name</span></button></span>`;
        const picture = 'data:image/svg+xml,<svg xmlns="http://www.w3.org/2000/svg" width="64" height="64"/>';
        await page.setContent(`<!DOCTYPE html><style>${css}</style><main><p>Written by ${person(`<img class="avatar" src='${picture}' alt="">`, 'a')}, by ${person('<span class="avatar">SL</span>', 'b')}, <span id="c">plain</span></p></main>`);
        for (const id of ['a', 'b', 'c']) console.log(id, (await page.locator(`#${id}`).boundingBox()).y);
    } finally {
        await browser?.close();
    }
})();
