const { chromium } = require('playwright')
const fs = require('node:fs'),
  assert = require('node:assert')
;(async () => {
  const browser = await chromium.launch({
    executablePath: process.env.CHROMIUM,
  })
  try {
    for (const width of [1280, 390]) {
      const page = await browser.newPage({
        ignoreHTTPSErrors: true,
        viewport: { width, height: 830 },
        timezoneId: width === 390 ? 'America/New_York' : 'Europe/Warsaw',
        colorScheme: width === 390 ? 'dark' : 'light',
      })
      page.setDefaultTimeout(5000)
      page.on('pageerror', (e) => console.error(e.message))
      const shot = async (label) => {
        await page.waitForTimeout(300)
        await page.screenshot({
          path: '/tmp/cloudbox-' + label + '-' + width + '.png',
        })
        assert(
          await page.evaluate(
            () => document.documentElement.scrollWidth <= innerWidth,
          ),
          label,
        )
      }
      await page.goto(process.env.PublicUrl || 'https://localhost:7443')
      await page.waitForSelector('#gate')
      await shot('login')
      await page.click('[href="#register"]')
      await page.waitForSelector('[name=email]')
      await shot('register')
      await page.click('[href="#login"]')
      await page.waitForSelector('form[data-form=login]')
      page.on('console', (m) => console.log(m.type(), m.text().slice(0, 120)))
      await page.fill('[name=name]', 'antoni')
      await page.fill(
        '[name=password]',
        fs
          .readFileSync(
            (process.env.DataDirectory || 'CloudBox/App_Data') +
              '/antoni.password',
            'utf8',
          )
          .trim(),
      )
      await page.click('form .primary')
      await page.waitForSelector('.toolbar').catch(async (e) => {
        console.log((await page.locator('body').innerText()).slice(0, 300))
        throw e
      })
      await shot('files')
      await page.click('[data-act=grid]')
      await shot('grid')
      await page.click('[data-act=folder]')
      await page.waitForSelector('dialog form')
      await page.keyboard.press('Escape')
      if (width === 390) await page.click('[data-act=panel]')
      await page.click('[data-id=activity]')
      await page.waitForSelector('time')
      console.log(
        width,
        await page.locator('time').first().getAttribute('title'),
      )
      await shot('activity')
      await page.close()
    }
  } finally {
    await browser.close()
  }
})().catch((err) => {
  console.error(err)
  process.exitCode = 1
})
