import { AxeBuilder } from '@axe-core/playwright'
import { expect, test, type Page, type WebSocketRoute } from '@playwright/test'
import { fileURLToPath } from 'node:url'

const fixture = fileURLToPath(new URL('../../backend/src/XalqOvozi.Api/DemoSamples/namuna-video.webm', import.meta.url))
const password = process.env.E2E_PASSWORD
if (!password) throw new Error('E2E_PASSWORD must match the seeded demo password.')

async function signIn(page: Page, login: string) {
  await page.goto('/login')
  await page.getByLabel('Login').fill(login)
  await page.getByLabel('Parol', { exact: true }).fill(password!)
  await page.getByRole('button', { name: 'Kirish', exact: true }).click()
  const heading = login.startsWith('water.employee') ? 'Menga biriktirilgan murojaatlar' : 'Umumiy ko‘rinish'
  await expect(page.getByRole('heading', { name: heading })).toBeVisible({ timeout: 15_000 })
  await expect(page.getByRole('heading', { name: 'Jami murojaatlar', exact: true })).toBeVisible()
}

async function enterCitizen(page: Page, recipient: string) {
  await page.goto('/')
  await page.getByRole('link', { name: 'Murojaat yuborish' }).click()
  await page.getByLabel('Ism va familiyangiz').fill('Test Fuqaro')
  await page.getByLabel('Telefon raqamingiz').fill('+998 90 123 45 67')
  if (recipient) await page.getByLabel('Qaysi tashkilotga?').selectOption({ label: recipient })
  await page.getByRole('button', { name: 'Davom etish' }).click()
}

async function readReceipt(page: Page) {
  await page.getByRole('button', { name: 'Tasdiqlashga o‘tish' }).click()
  await page.getByLabel('Maxfiylik shartlariga roziman').check()
  await page.getByRole('button', { name: 'Murojaatni yuborish' }).click()
  await expect(page.getByRole('heading', { name: 'Qabul qilindi!' })).toBeVisible()
  const reference = await page.getByText(/^MR-\d{4}-\d+$/).innerText()
  const code = await page.getByText(/^[a-f0-9]{32}$/).innerText()
  return { reference, code }
}

async function act(page: Page, name: string, fill?: () => Promise<unknown>) {
  await page.getByRole('button', { name, exact: true }).click()
  if (fill) await fill()
  await page.getByRole('button', { name: 'Tasdiqlash', exact: true }).click()
  await expect(page.getByRole('status').filter({ hasText: 'Amal saqlandi.' })).toBeVisible()
}

test('audio reaches both open dashboards, stays private, and completes the citizen lifecycle', async ({ browser, page }) => {
  const supervisorSession = await browser.newContext()
  const waterSession = await browser.newContext()
  const unrelatedSession = await browser.newContext()
  const workerSession = await browser.newContext()
  try {
    const supervisor = await supervisorSession.newPage()
    const water = await waterSession.newPage()
    const unrelated = await unrelatedSession.newPage()
    const worker = await workerSession.newPage()
    await signIn(supervisor, 'hokim.admin')
    await Promise.all([signIn(water, 'water.admin'), signIn(unrelated, 'electric.admin'), signIn(worker, 'water.employee')])
    for (const staff of [supervisor, water, unrelated, worker]) {
      await expect(staff.getByLabel('Qidiruv')).toBeVisible()
      await expect(staff.getByText('Yuklanmoqda…')).toHaveCount(0)
    }

    await page.addInitScript(() => {
      const devices = navigator.mediaDevices
      if (!devices) return
      const original = devices.getUserMedia.bind(devices)
      devices.getUserMedia = async (constraints) => {
        const stream = await original(constraints)
        Object.defineProperty(window, '__testTracks', { value: stream.getTracks(), configurable: true })
        return stream
      }
    })
    await enterCitizen(page, 'Suv ta’minoti')
    await page.getByRole('button', { name: 'Yozishni boshlash' }).click()
    await expect(page.getByText('00:01')).toBeVisible()
    await page.getByRole('button', { name: 'Yozishni yakunlash' }).click()
    await expect(page.locator('audio')).toBeVisible()
    await expect.poll(() => page.evaluate(() =>
      (Reflect.get(window, '__testTracks') as MediaStreamTrack[]).map((track) => track.readyState))).toEqual(['ended'])

    const { reference, code } = await readReceipt(page)
    await Promise.all([supervisor, water].map((staff) =>
      expect(staff.getByRole('link', { name: new RegExp(reference) })).toBeVisible({ timeout: 2000 })))
    await expect(unrelated.getByText(reference)).toHaveCount(0)
    await expect(worker.getByText(reference)).toHaveCount(0)
    await water.getByRole('link', { name: new RegExp(reference) }).click()
    await expect(water.getByRole('heading', { name: reference, exact: true })).toBeVisible()
    const audio = water.locator('audio')
    await expect(audio).toBeVisible()
    await expect.poll(() => audio.evaluate((element: HTMLAudioElement) => element.readyState)).toBeGreaterThanOrEqual(1)
    const media = (await audio.getAttribute('src'))!
    expect((await unrelated.request.get(media)).status()).toBe(404)
    expect((await page.request.get(media)).status()).toBe(401)

    await act(water, 'Qabul qilish')
    await act(water, 'Mas’ul belgilash', () => water.getByLabel('Mas’ul xodim').selectOption({ label: 'Aziza Ismoilova' }))
    await worker.getByRole('link', { name: new RegExp(reference) }).click()
    await act(worker, 'Ishni boshlash')
    await act(worker, 'Javob e’lon qilish', () => worker.getByLabel('Fuqaro ko‘radigan javob').fill('Namoyish javobi. Tekshiruv yakunlandi.'))
    await supervisor.getByRole('link', { name: new RegExp(reference) }).click()
    await act(supervisor, 'Yakunlash')

    await page.getByRole('link', { name: 'Holatni tekshirish' }).click()
    await page.getByLabel('Murojaat raqami').fill(reference)
    await page.getByLabel('Maxfiy tekshirish kodi').fill(code)
    await page.getByRole('button', { name: 'Holatni tekshirish' }).click()
    await expect(page.getByText('Namoyish javobi. Tekshiruv yakunlandi.')).toBeVisible()
    await expect(page.getByText('Yakunlangan', { exact: true })).toBeVisible()
    await expect(page.getByText('Test Fuqaro')).toHaveCount(0)
  } finally {
    await Promise.all([supervisorSession.close(), waterSession.close(), unrelatedSession.close(), workerSession.close()])
  }
})

test('permission denial offers video file fallback, manual triage and authorized playback', async ({ browser, page }) => {
  const supervisorSession = await browser.newContext()
  const recipientSession = await browser.newContext()
  try {
    await page.addInitScript(() => {
      if (navigator.mediaDevices) navigator.mediaDevices.getUserMedia = () =>
        Promise.reject(new DOMException('Denied for acceptance test', 'NotAllowedError'))
    })
    await enterCitizen(page, '')
    await page.getByRole('button', { name: 'Video', exact: true }).click()
    await page.getByRole('button', { name: 'Yozishni boshlash' }).click()
    await expect(page.getByRole('alert')).toContainText('ruxsat berilmadi')
    await page.getByLabel('Tayyor faylni yuklash').setInputFiles(fixture)
    await expect(page.locator('video.media-player:visible')).toBeVisible()
    await page.getByRole('button', { name: 'Qayta yozish' }).click()
    await expect(page.getByRole('button', { name: 'Tasdiqlashga o‘tish' })).toBeDisabled()
    await page.getByLabel('Tayyor faylni yuklash').setInputFiles(fixture)
    const { reference } = await readReceipt(page)
    const supervisor = await supervisorSession.newPage()
    const recipient = await recipientSession.newPage()
    await Promise.all([signIn(supervisor, 'hokim.operator'), signIn(recipient, 'electric.admin')])
    await supervisor.getByRole('link', { name: 'Saralash navbati' }).click()
    await supervisor.getByRole('link', { name: new RegExp(reference) }).click()
    await act(supervisor, 'Yo‘naltirish', async () => {
      await supervisor.getByLabel('Qabul qiluvchi tashkilot').selectOption({ label: 'Elektr ta’minoti' })
      await supervisor.getByLabel('Sabab', { exact: true }).fill('Video vakolatlarga muvofiq ko‘rib chiqildi.')
      await supervisor.getByLabel(/Murojaatni ko‘rib chiqdim/).check()
    })
    await recipient.getByRole('link', { name: new RegExp(reference) }).click()
    const player = recipient.locator('video')
    await expect(player).toBeVisible()
    await expect.poll(() => player.evaluate((element: HTMLVideoElement) => element.videoWidth)).toBe(128)
  } finally {
    await Promise.all([supervisorSession.close(), recipientSession.close()])
  }
})

test('public and staff screens reflow, with keyboard access and automated accessibility checks', async ({ page }) => {
  for (const width of [320, 390, 768, 1024, 1440]) {
    await page.setViewportSize({ width, height: 850 })
    await page.goto('/')
    await expect(page.getByRole('heading', { name: 'Sizni eshitamiz!' })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
    await page.keyboard.press('Tab')
    await expect(page.getByRole('link', { name: 'Asosiy mazmunga o‘tish' })).toBeFocused()
  }

  await page.setViewportSize({ width: 390, height: 850 })
  await page.getByRole('link', { name: 'Murojaat yuborish' }).click()
  const publicScan = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa', 'wcag22aa']).analyze()
  expect(publicScan.violations).toEqual([])
  await signIn(page, 'hokim.admin')
  for (const width of [320, 390, 768, 1024, 1440]) {
    await page.setViewportSize({ width, height: 850 })
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
  }
  const staffScan = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21aa', 'wcag22aa']).analyze()
  expect(staffScan.violations).toEqual([])
})

test('records a camera clip with audio, reviews it and submits through the real media endpoint', async ({ page }) => {
  await enterCitizen(page, '')
  await page.getByRole('button', { name: 'Video', exact: true }).click()
  await page.getByRole('button', { name: 'Yozishni boshlash' }).click()
  await expect(page.getByText('00:01')).toBeVisible()
  await page.getByRole('button', { name: 'Yozishni yakunlash' }).click()
  await expect(page.locator('video[controls]')).toBeVisible()
  await readReceipt(page)
})

test('recovers a lost receipt with the same recording and catches up after a disconnected dashboard', async ({ browser, page }) => {
  const staffContext = await browser.newContext()
  let resume: (() => void) | undefined
  try {
    const supervisor = await staffContext.newPage()
    let channel: WebSocketRoute | undefined
    let connected = 0
    await supervisor.routeWebSocket(/\/hubs\/appeals\?/, (socket) => {
      socket.connectToServer().onMessage((message) => {
        if (String(message) === '{}\u001e') connected++
        socket.send(message)
      })
      channel = socket
    })
    await signIn(supervisor, 'hokim.admin')
    await expect.poll(() => connected).toBeGreaterThan(0)
    const firstConnectionCount = connected
    const pause = new Promise<void>((resolve) => { resume = resolve })
    await supervisor.route('**/hubs/appeals/negotiate?*', async (route) => {
      await pause
      await route.continue()
    })
    await channel!.close({ code: 1011, reason: 'Acceptance test network drop' })

    await page.addInitScript(() => {
      const send = XMLHttpRequest.prototype.send
      let discarded = false
      XMLHttpRequest.prototype.send = function (body) {
        if (!discarded && body instanceof FormData) {
          const receive = this.onload
          this.onload = function (event) {
            if (this.status === 201 && !discarded) {
              discarded = true
              this.onerror?.call(this, new ProgressEvent('error'))
            } else {
              receive?.call(this, event)
            }
          }
        }
        return send.call(this, body)
      }
    })
    await enterCitizen(page, '')
    await page.getByRole('button', { name: 'Video', exact: true }).click()
    await page.getByLabel('Tayyor faylni yuklash').setInputFiles(fixture)
    const commit = page.waitForResponse((response) => response.url().endsWith('/public/appeals') && response.status() === 201)
    await page.getByRole('button', { name: 'Tasdiqlashga o‘tish' }).click()
    await page.getByLabel('Maxfiylik shartlariga roziman').check()
    await page.getByRole('button', { name: 'Murojaatni yuborish' }).click()
    await expect(page.getByRole('alert')).toContainText('Yuborish tasdiqlanmadi')
    await expect(page.locator('video[controls]')).toBeVisible()
    const { referenceNumber: originalReference } = await (await commit).json() as { referenceNumber: string }

    const retry = page.waitForResponse((response) => response.url().endsWith('/public/appeals') && response.status() === 200)
    await page.getByRole('button', { name: 'Qayta yuborish' }).click()
    await retry
    await expect(page.getByRole('heading', { name: 'Qabul qilindi!' })).toBeVisible()
    await expect(page.getByText(originalReference, { exact: true })).toBeVisible()
    resume?.()
    await expect.poll(() => connected).toBeGreaterThan(firstConnectionCount)
    await expect(supervisor.getByRole('link', { name: new RegExp(originalReference) })).toHaveCount(1, { timeout: 7000 })
  } finally {
    resume?.()
    await staffContext.close()
  }
})

test('global administrator manages recipients, staff activation and password reset', async ({ browser, page }) => {
  const accountContext = await browser.newContext()
  try {
    await signIn(page, 'superadmin.demo')
    await page.getByRole('link', { name: 'Tashkilotlar', exact: true }).click()
    await page.getByRole('button', { name: 'Tashkilot qo‘shish' }).click()
    const suffix = Date.now().toString(36)
    const organization = 'Demo xizmat ' + suffix
    const login = 'managed.' + suffix
    const original = 'Local-managed!429'
    const reset = 'Local-updated!429'
    await page.getByLabel('Nomi', { exact: true }).fill(organization)
    await page.getByLabel('Nazorat qiluvchi hokimlik').selectOption({ label: 'Demo Hokimlik' })
    await page.getByLabel('Fuqarolar ro‘yxatida ko‘rsatish').check()
    await page.getByRole('button', { name: 'Saqlash', exact: true }).click()
    await expect(page.getByText(organization, { exact: true })).toBeVisible()
    const publicOrgs = await page.request.get('/api/v1/public/organizations')
    expect(await publicOrgs.json()).toEqual(expect.arrayContaining([expect.objectContaining({ name: organization })]))

    await page.getByRole('link', { name: 'Xodimlar', exact: true }).click()
    await page.getByRole('button', { name: 'Xodim qo‘shish' }).click()
    await page.getByLabel('Ism va familiya', { exact: true }).fill('Demo Xodim')
    await page.getByLabel('Login', { exact: true }).fill(login)
    await page.getByRole('combobox', { name: 'Tashkilot', exact: true }).selectOption({ label: organization })
    await page.getByRole('combobox', { name: 'Rol', exact: true }).selectOption('OrganizationEmployee')
    await page.getByLabel(/Yangi parol/).fill(original)
    await page.getByRole('button', { name: 'Saqlash', exact: true }).click()
    const row = page.getByRole('listitem').filter({ hasText: login })
    await expect(row).toBeVisible()
    await row.getByRole('button', { name: /parolini yangilash/ }).click()
    await page.getByLabel(/Yangi parol/).fill(reset)
    await page.getByRole('button', { name: 'Saqlash', exact: true }).click()
    await expect(page.getByRole('status').filter({ hasText: 'Parol yangilandi.' })).toBeVisible()

    const managed = await accountContext.newPage()
    await managed.goto('/login')
    await managed.getByLabel('Login', { exact: true }).fill(login)
    await managed.getByLabel('Parol', { exact: true }).fill(reset)
    await managed.getByRole('button', { name: 'Kirish', exact: true }).click()
    await expect(managed.getByRole('heading', { name: 'Menga biriktirilgan murojaatlar' })).toBeVisible()
    await row.getByRole('button', { name: /hisobini tahrirlash/ }).click()
    await page.getByLabel('Hisob faol').uncheck()
    await page.getByRole('button', { name: 'Saqlash', exact: true }).click()
    await expect(row.getByText('Nofaol', { exact: true })).toBeVisible()
    await expect.poll(async () => (await managed.request.get('/api/v1/auth/me')).status()).toBe(401)
  } finally {
    await accountContext.close()
  }
})

test('mobile filters validate dates, apply a media filter and reset the queue', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await signIn(page, 'hokim.operator')
  await page.getByRole('button', { name: 'Filtrlar' }).click()
  await page.getByLabel('Boshlanish sanasi').fill('2026-12-20')
  await page.getByLabel('Tugash sanasi').fill('2026-12-19')
  await page.getByRole('button', { name: 'Izlash' }).click()
  await expect(page.getByRole('alert')).toContainText('Tugash sanasi')
  await page.getByLabel('Boshlanish sanasi').clear()
  await page.getByLabel('Tugash sanasi').clear()
  await page.getByLabel('Yozuv turi').selectOption('Video')
  await page.getByRole('button', { name: 'Izlash' }).click()
  await expect(page).toHaveURL(/mediaType=Video/)
  await expect(page.locator('.appeal-kind').first()).toHaveText('Video')
  await page.getByRole('button', { name: 'Tozalash' }).click()
  await expect(page).toHaveURL(/staff\/dashboard$/)
  await expect(page.getByLabel('Yozuv turi')).toBeHidden()
})

test('phone navigation preserves filtered queues and restores focus after editing', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await signIn(page, 'superadmin.demo')
  const menu = page.getByRole('button', { name: 'Menyu' })
  await menu.click()
  await page.keyboard.press('Escape')
  await expect(menu).toBeFocused()
  await page.getByRole('button', { name: 'Tashkilotlar bo‘yicha' }).click()
  await expect(page.getByRole('meter').first()).toBeVisible()

  await menu.click()
  await page.getByRole('link', { name: 'Murojaatlar', exact: true }).click()
  await page.getByLabel('Qidiruv').fill('Namuna')
  await page.getByRole('button', { name: 'Izlash' }).click()
  await expect(page).toHaveURL(/search=Namuna/)
  await page.getByRole('link', { name: /Namuna/ }).first().click()
  await page.getByRole('link', { name: 'Murojaatlar', exact: true }).click()
  await expect(page.getByLabel('Qidiruv')).toHaveValue('Namuna')

  await menu.click()
  await page.getByRole('link', { name: 'Xodimlar', exact: true }).click()
  await page.getByLabel('Qidiruv').fill('water.employee2')
  const edit = page.getByRole('button', { name: /hisobini tahrirlash/ })
  await expect(edit).toHaveCount(1)
  await edit.click()
  await expect(page.getByRole('dialog')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await expect(edit).toBeFocused()
  await expect(page.getByLabel('Qidiruv')).toHaveValue('water.employee2')
})
