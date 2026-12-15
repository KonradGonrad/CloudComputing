const { chromium } = require('playwright')
const assert = require('node:assert/strict')
;(async () => {
  const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM,
  })
  try {
    const page = await browser.newPage()
    page.setDefaultTimeout(4500)
    let calls = 0,
      release
    const hold = new Promise((resolve) => {
      release = resolve
    })
    await page.route('https://test.invalid/**', async (route) => {
      const path = new URL(route.request().url()).pathname
      if (path === '/api/features')
        return route.fulfill({ json: { emailEnabled: true } })
      if (path === '/api/me') return route.fulfill({ status: 401 })
      if (path === '/api/register') {
        calls++
        await hold
        return route.fulfill({ status: 204 })
      }
      if (['/', '/style.css', '/app.js'].includes(path))
        return route.fulfill({
          path: 'CloudBox/wwwroot' + (path === '/' ? '/index.html' : path),
        })
      return route.abort()
    })
    await page.goto('https://test.invalid/')
    await page.click('[href="#register"]')
    await page.waitForSelector('form[data-form=register]')
    for (const [name, value] of Object.entries({
      name: 'example',
      email: 'example@example.test',
      password: 'Example1!',
      confirm: 'Example1!',
    }))
      await page.fill('[name=' + name + ']', value)
    await page.locator('form .primary').click()
    await page.waitForTimeout(100)
    assert.equal(calls, 1)
    assert.ok(
      await page.locator('form .primary').isDisabled(),
      'Pending registration must disable submit',
    )
    if (process.env.SHOTS)
      await page
        .locator('.entry')
        .screenshot({ path: process.env.SHOTS + '/waiting.png' })
    await page.waitForSelector('[role=status]:visible')
    await page.evaluate(() => document.querySelector('form').requestSubmit())
    assert.equal(calls, 1)
    release()
    await page.getByText('Verification email sent').first().waitFor()
    if (process.env.SHOTS) {
      await page.waitForTimeout(330)
      await page
        .locator('.entry')
        .screenshot({ path: process.env.SHOTS + '/sent.png' })
    }
    await page.waitForSelector('form[data-form=login]')
    assert.equal(calls, 1)
    console.log('PASS: pending, single request, confirmed send and sign-in')
  } finally {
    await browser.close()
  }
})().catch((err) => {
  console.error(err)
  process.exitCode = 1
})
