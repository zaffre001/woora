// Draws the pictures for link previews (og:image), 1200×630, from the pages beside this file.
// node docs/og/make.js, with Playwright. web/publish.sh copies the results to the pages' img folder.
const { chromium } = require('playwright'), path = require('path')
;(async () => {
  const browser = await chromium.launch(), page = await browser.newPage({ viewport: { width: 1200, height: 630 } })
  for (const name of ['woora', 'jelly']) {
    await page.goto('file://' + path.join(__dirname, name + '.html')); await page.waitForLoadState('networkidle')
    await page.evaluate(() => Promise.all([...document.images].map(i => i.decode())))
    await page.screenshot({ path: path.join(__dirname, name + '.png') }); console.log(name + '.png')
  }
  await browser.close()
})()
