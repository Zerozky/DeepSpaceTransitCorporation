// Optional offline export. Use the project's own art and a synthetic company.
'use strict'
const { chromium } = require('playwright')
const fs = require('node:fs')
const path = require('node:path')
const { pathToFileURL } = require('node:url')
const assert = require('node:assert/strict')

const root = path.resolve(__dirname, '..')
const gallery = ['map', 'origins', 'fleet', 'track', 'estate']

async function render() {
    const browser = await chromium.launch({ executablePath: process.env.TRANSIT_BROWSER, headless: true })
    try {
        const page = await browser.newPage({
            viewport: { width: 1280, height: 980 }, deviceScaleFactor: 1.25, offline: true
        })
        const errors = []
        page.on('pageerror', error => errors.push(error.message))
        const url = pathToFileURL(path.join(root, 'art/Workshop.html'))
        await page.goto(url.href + '?gallery')
        await page.evaluate(async () => {
            await document.fonts.ready
            await Promise.all([...document.images].map(image => image.decode()))
        })
        const clipped = await page.locator('[data-label],footer,header').evaluateAll(nodes => nodes
            .filter(n => n.scrollWidth > n.clientWidth + 2 || n.scrollHeight > n.clientHeight + 2)
            .map(n => n.textContent))
        assert.deepEqual(clipped, [], 'Check text overflow in Workshop.html')
        const articles = await page.locator('article').all()
        assert.deepEqual(await Promise.all(articles.map(el => el.getAttribute('id'))), gallery)
        const media = new Map()
        media.set('preview.png', await page.locator('main').screenshot({ scale: 'css' }))
        for (const [i, slide] of articles.entries()) {
            media.set(`gallery/0${i + 1}-${gallery[i]}.jpg`, await slide.screenshot({ type: 'jpeg', quality: 95 }))
        }
        assert.deepEqual(errors, [])
        for (const [file, image] of media) assert(image.length < 1048576, file + ' too large')
        return media
    } finally {
        await browser.close()
    }
}

async function main() {
    const mode = process.argv[2] ?? '--check'
    assert(['--check', '--export'].includes(mode), 'Expected --check or --export')
    const media = await render()
    for (const [name, image] of media) {
        const target = path.join(root, 'workshop', name)
        if (mode === '--export') fs.writeFileSync(target, image)
        else assert(fs.readFileSync(target).equals(image), name + ' differs from this local render')
        console.log(mode, name, image.length)
    }
}

main().catch(error => { console.error(error); process.exitCode = 1 })
