const { chromium } = require('playwright-core');
const fs = require('fs');
const os = require('os');
const path = require('path');

const here = __dirname;
const shots = path.join(here, 'shots');
fs.mkdirSync(shots, { recursive: true });
const [port, localPort] = fs.readFileSync(path.join(here, 'ready'), 'utf8').split(' ');
const portal = `http://portal.portal.test:${port}`;
const dev = `http://dev.portal.test:${port}`;
const password = 'correct horse battery';
const step = text => console.log(`STEP ${text}`);
const wait = ms => new Promise(done => setTimeout(done, ms));

async function mailLink(kind) {
    for (let i = 0; i < 100; i++) {
        if (fs.existsSync(path.join(here, 'mail'))) {
            const text = fs.readFileSync(path.join(here, 'mail'), 'utf8').replace(/=\r?\n/g, '').replace(/=3D/g, '=');
            const found = [...text.matchAll(new RegExp(`${kind}\\?token=([A-Za-z0-9_-]+)`, 'g'))];
            if (found.length) return `${portal}/${kind}?token=${found.at(-1)[1]}`;
        }
        await wait(200);
    }
    throw new Error(`no ${kind} mail`);
}

(async () => {
    let browser;
    let last;
    try {
        browser = await chromium.launch({
            executablePath: path.join(os.homedir(), '.cache/ms-playwright/chromium-1248/chrome-linux64/chrome'),
            args: ['--host-resolver-rules=MAP *.portal.test 127.0.0.1', `--unsafely-treat-insecure-origin-as-secure=${portal},${dev}`, '--no-proxy-server'],
        });
        const problems = [];
        last = async () => { console.log('PROBLEMS', JSON.stringify(problems, null, 1)); for (const context of browser.contexts()) for (const page of context.pages()) { await page.screenshot({ path: path.join(shots, 'failed.png'), fullPage: true }); console.log('AT', page.url(), (await page.locator('body').innerText()).slice(0, 600)); } };
        const watch = page => {
            page.on('console', message => { if (message.type() === 'error') problems.push(`${page.url()}: ${message.text()}`); });
            page.on('pageerror', error => problems.push(`${page.url()}: ${error.message}`));
        };
        const open = async (context) => { const page = await context.newPage(); watch(page); page.setDefaultTimeout(30000); return page; };
        const shot = (page, name) => page.screenshot({ path: path.join(shots, `${name}.png`), fullPage: true });

        const samContext = await browser.newContext({ viewport: { width: 1280, height: 800 } });
        const sam = await open(samContext);
        const session = await samContext.newCDPSession(sam);
        await session.send('WebAuthn.enable');
        await session.send('WebAuthn.addVirtualAuthenticator', { options: { protocol: 'ctap2', transport: 'internal', hasResidentKey: true, hasUserVerification: true, isUserVerified: true, automaticPresenceSimulation: true } });

        step('login');
        await sam.goto(`${portal}/login`);
        await sam.getByRole('button', { name: 'Sign In With Passkey' }).waitFor();
        await shot(sam, '01-login');

        step('signup');
        await sam.goto(`${portal}/signup`);
        await sam.getByLabel('Display Name').fill('Kim Park');
        await sam.getByLabel('Email').fill('kim@example.test');
        await sam.getByLabel(/^Password/).fill(password);
        await sam.getByRole('button', { name: 'Sign Up' }).click();
        await sam.getByText('Check your mail').waitFor();
        await shot(sam, '02-signup');

        step('confirm');
        await sam.goto(await mailLink('confirm'));
        await sam.getByLabel('Password').fill(password);
        await sam.getByRole('button', { name: 'Confirm' }).click();
        await sam.getByRole('heading', { name: 'Modules' }).waitFor();

        step('account');
        await sam.goto(`${portal}/account`);
        await sam.getByRole('button', { name: 'Sign Out Everywhere' }).waitFor();
        if (await sam.locator('input[type=password]').count() !== 0) problems.push('password field on account page');
        const picture = await sam.screenshot({ clip: { x: 0, y: 0, width: 640, height: 400 } });
        await sam.locator('input[type=file]').setInputFiles({ name: 'me.png', mimeType: 'image/png', buffer: picture });
        await sam.locator('img.avatar.big').waitFor();

        step('add passkey');
        await sam.getByRole('button', { name: 'Add Passkey' }).click();
        const dialog = sam.getByRole('dialog');
        await shot(sam, '03-add-passkey');
        await dialog.getByLabel('Name').fill('Laptop');
        await dialog.getByLabel('Password').fill(password);
        await dialog.getByRole('button', { name: 'Add', exact: true }).click();
        await sam.getByRole('cell', { name: /Laptop/ }).waitFor();
        await shot(sam, '04-account');

        step('menu');
        await sam.locator('button.account-button.me').click();
        await sam.locator('#account-menu').getByRole('link', { name: 'Sign Out' }).waitFor();
        await sam.screenshot({ path: path.join(shots, '05-menu.png') });
        console.log('MENU', (await sam.locator('#account-menu').innerText()).replace(/\n/g, ' | '));
        await sam.keyboard.press('Escape');

        step('passkey sign in');
        await sam.goto(`${portal}/logout`);
        await sam.getByRole('button', { name: 'Sign Out' }).click();
        await sam.getByRole('button', { name: 'Sign In With Passkey' }).click();
        await sam.getByRole('heading', { name: 'Modules' }).waitFor();

        step('change password by passkey');
        await sam.goto(`${portal}/account`);
        await sam.getByRole('button', { name: 'Change Password' }).click();
        await sam.getByLabel(/^New Password/).fill('a brand new password');
        await sam.getByLabel('Repeat Password').fill('a brand new password');
        await sam.getByRole('button', { name: 'Use Passkey' }).click();
        await sam.getByText('Password changed').waitFor();

        step('wrong password in popup');
        await sam.getByRole('button', { name: 'Delete Account' }).click();
        await sam.getByRole('dialog').getByLabel('Delete For Good').check();
        await sam.getByRole('dialog').getByLabel('Password').fill('not it at all');
        await sam.getByRole('dialog').getByRole('button', { name: 'Delete', exact: true }).click();
        await sam.getByRole('dialog').getByText('The password is wrong').waitFor();
        await shot(sam, '06-delete-refused');
        await sam.getByRole('dialog').getByRole('button', { name: 'Close' }).last().click();

        step('admin');
        const adminContext = await browser.newContext({ viewport: { width: 1280, height: 800 } });
        const admin = await open(adminContext);
        await admin.goto(`${portal}/login`);
        await admin.getByLabel('Email').fill('admin@example.test');
        await admin.getByLabel('Password').fill(password);
        await admin.getByRole('button', { name: 'Sign In', exact: true }).click();
        await admin.getByRole('dialog', { name: 'Choose A Name' }).waitFor();
        await shot(admin, '07-choose-name');
        await admin.getByLabel('Display Name').fill('Kim Park');
        await admin.getByRole('dialog').getByRole('button', { name: 'Save' }).click();
        await admin.getByRole('dialog').getByText('taken').waitFor();
        await admin.getByLabel('Display Name').fill('Ada Admin');
        await admin.getByRole('dialog').getByRole('button', { name: 'Save' }).click();
        await admin.getByRole('dialog').waitFor({ state: 'detached' });

        await admin.goto(`${portal}/admin/modules`);
        await admin.locator('.tabbar').waitFor();
        await admin.getByRole('cell', { name: 'Dev' }).first().waitFor();
        await shot(admin, '08-modules');

        await admin.goto(`${portal}/admin/users`);
        await admin.getByLabel('Filter Users').fill('kim');
        await admin.getByRole('link', { name: /Kim Park/ }).waitFor();
        console.log('ROWS', await admin.locator('tbody tr').count());
        await shot(admin, '09-users');
        await admin.getByRole('link', { name: /Kim Park/ }).click();
        const popup = admin.getByRole('dialog');
        await popup.getByRole('button', { name: 'Verify' }).click();
        await popup.getByRole('button', { name: 'Remove Verification' }).waitFor();
        await popup.getByLabel('Creator').check();
        await popup.getByRole('button', { name: 'Save' }).click();
        await popup.getByText('Roles saved').waitFor();
        await popup.getByRole('button', { name: 'Password Link' }).click();
        await popup.locator('code.link').waitFor();
        await shot(admin, '10-user-popup');
        await popup.getByRole('button', { name: 'Close' }).last().click();
        await popup.waitFor({ state: 'detached' });

        await admin.goto(`${portal}/admin/settings`);
        await admin.getByLabel('Confirm Email Addresses').waitFor();
        await shot(admin, '11-settings');
        await admin.getByLabel('Limit Sign-Up Mail').uncheck();
        await admin.locator('form', { has: admin.getByLabel('Confirm Email Addresses') }).getByRole('button', { name: 'Save' }).click();
        await admin.getByText('Saved.').waitFor();
        await admin.reload();
        await admin.getByLabel('Confirm Email Addresses').waitFor();
        console.log('MAIL LIMIT CHECKED', await admin.getByLabel('Limit Sign-Up Mail').isChecked());

        step('person card');
        const ids = await admin.evaluate(async () => (await (await fetch('/api/admin/users', { credentials: 'include' })).json()).users.map(user => [user.name, user.id]));
        const kim = ids.find(user => user[0] === 'Kim Park')[1];
        const lee = ids.find(user => user[0] === 'Sam Lee')[1];
        await admin.goto(`${portal}/?p=${kim}&p=${lee}&p=gone`);
        const name = admin.locator('#temp .person-name', { hasText: 'Sam Lee' });
        await name.waitFor();
        await name.click();
        const card = admin.locator('#temp .person-card:popover-open');
        await card.getByRole('button', { name: 'Verify' }).waitFor();
        await admin.screenshot({ path: path.join(shots, '12-person-card.png') });
        await card.getByRole('button', { name: 'Verify' }).click();
        await card.getByRole('button', { name: 'Remove Verification' }).waitFor();
        await name.locator('.verified').waitFor();
        console.log('CARD', (await card.innerText()).replace(/\n/g, ' | '));
        await admin.screenshot({ path: path.join(shots, '13-person-verified.png') });
        await name.click();
        await wait(300);
        console.log('CARD OPEN AFTER SECOND CLICK', await admin.locator('.person-card:popover-open').count());
        await admin.mouse.move(5, 500);
        await admin.locator('#temp .person-name', { hasText: 'Kim Park' }).hover();
        await admin.locator('.person-card:popover-open').waitFor();
        await admin.mouse.move(5, 500);
        await wait(600);
        console.log('CARD OPEN AFTER LEAVING', await admin.locator('.person-card:popover-open').count());
        console.log('TEMP', await admin.locator('#temp').innerText());

        step('phone');
        await admin.setViewportSize({ width: 390, height: 800 });
        await admin.goto(`${portal}/admin/users`);
        await admin.locator('.tabbar').waitFor();
        await admin.locator('tbody tr').first().waitFor();
        await shot(admin, '14-users-phone');
        await admin.goto(`${portal}/admin/settings`);
        await admin.getByLabel('Confirm Email Addresses').waitFor();
        await shot(admin, '15-settings-phone');

        step('dev');
        await admin.setViewportSize({ width: 1280, height: 800 });
        await admin.goto(`${dev}/_portal/signin?return=%2F`);
        await admin.locator('button.account-button.me').waitFor();
        await wait(3000);
        await admin.locator('button.account-button.me').click();
        console.log('DEV MENU', (await admin.locator('#account-menu').innerText()).replace(/\n/g, ' | '));
        await admin.screenshot({ path: path.join(shots, '16-dev-menu.png') });

        step('visitor on dev');
        const visitorContext = await browser.newContext({ viewport: { width: 1280, height: 800 } });
        const visitor = await open(visitorContext);
        await visitor.goto(`${dev}/`);
        await visitor.locator('button.account-button.me').waitFor();
        await wait(2000);
        await visitor.locator('button.account-button.me').click();
        console.log('VISITOR MENU', (await visitor.locator('#account-menu').innerText()).replace(/\n/g, ' | '));
        await visitor.screenshot({ path: path.join(shots, '17-visitor-menu.png') });

        console.log('PROBLEMS', JSON.stringify(problems, null, 1));
    } catch (error) {
        await last?.();
        throw error;
    } finally {
        await browser?.close();
    }
})().catch(error => { console.error('FAILED', error.message); process.exitCode = 1; });
