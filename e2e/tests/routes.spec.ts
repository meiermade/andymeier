import { expect, test } from '@playwright/test'

const isRemote = process.env.E2E_SCOPE === 'deployed'
const siteBaseUrl = process.env.SITE_E2E_BASE_URL ?? (isRemote ? 'https://andymeier.dev' : 'http://127.0.0.1:5051')
const otelEndpoint = isRemote ? 'https://otel.meiermade.com' : 'https://otel.test'
const expectedAnalyticsMode = process.env.E2E_EXPECTED_ANALYTICS_MODE
const isTelemetryScriptRequest = (url: string) => /^\/js\/telemetry(?:\.[a-f0-9]+)?\.js$/.test(new URL(url).pathname)
const testImage = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=', 'base64')

test.beforeEach(async ({ page }) => {
  if (!isRemote) {
    await page.route('https://assets.meiermade.com/andymeier/articles/**', route =>
      route.fulfill({ contentType: 'image/png', body: testImage }),
    )
  }

  await page.context().addCookies([{
    name: 'analytics-consent',
    value: 'v1.declined.2026-08-16.0',
    url: siteBaseUrl,
    sameSite: 'Lax',
  }])
})

test('recognizes local and fingerprinted telemetry script requests', () => {
  expect(isTelemetryScriptRequest('https://andymeier.dev/js/telemetry.js')).toBe(true)
  expect(isTelemetryScriptRequest('https://andymeier.dev/js/telemetry.033ef8688173.js')).toBe(true)
  expect(isTelemetryScriptRequest('https://andymeier.dev/js/privacy.8683adb54986.js')).toBe(false)
})

test('homepage renders recent articles', async ({ page }) => {
  const response = await page.goto('/', { waitUntil: 'domcontentloaded' })

  expect(response?.status()).toBe(200)
  expect(response?.headers()['strict-transport-security']).toContain('max-age=')
  expect(response?.headers()['x-content-type-options']).toBe('nosniff')
  expect(response?.headers()['referrer-policy']).toBe('strict-origin-when-cross-origin')
  expect(response?.headers()['content-security-policy']).toContain("frame-ancestors 'none'")
  await expect(page.getByRole('heading', { name: 'Andy Meier', exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Meier Made, LLC', exact: true })).toHaveAttribute('href', 'https://meiermade.com')
  await expect(page.getByText('Originally from St. Louis, Missouri', { exact: false })).toBeVisible()
  await expect(page.getByText('The opinions shared here are my own.', { exact: false })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Recent articles', exact: true })).toBeVisible()
  await expect(page.locator('#top-nav')).toHaveCSS('position', 'sticky')
  await expect(page.locator('#top-nav')).toHaveCSS('top', '0px')
  await expect(page.locator('#top-nav')).toHaveCSS('backdrop-filter', 'blur(12px)')
  await expect.poll(async () => page.locator('#top-nav').evaluate(nav => getComputedStyle(nav).backgroundColor)).toContain('/')
  await expect(page.getByRole('progressbar', { name: 'Article reading progress' })).toBeHidden()
})

test('native navigation restores the filtered article list and its scroll position', async ({ page }) => {
  const documents: string[] = []
  page.on('request', request => {
    if (request.isNavigationRequest()) documents.push(new URL(request.url()).pathname)
  })

  await page.goto('/')
  await page.locator('#nav-articles').click()
  await expect(page).toHaveTitle('Articles | Andy Meier')
  await expect(page.locator('#nav-articles')).toHaveAttribute('aria-current', 'page')
  await expect(page.locator('link[rel="canonical"]')).toHaveAttribute('href', 'https://andymeier.dev/articles')
  await page.getByRole('combobox', { name: 'Sort by' }).and(page.locator('button')).click()
  await page.getByRole('option', { name: 'Updated' }).click()
  await expect(page).toHaveURL('/articles?sort=updated')

  const infrastructureLink = page.getByRole('link', { name: 'Personal Infrastructure', exact: true })
  await infrastructureLink.evaluate(el => el.scrollIntoView({ block: 'center', behavior: 'instant' }))
  const listScrollY = await page.evaluate(() => scrollY)
  expect(listScrollY).toBeGreaterThan(0)
  await infrastructureLink.click()
  await expect(page).toHaveTitle('Personal Infrastructure | Andy Meier')
  await expect(page.locator('link[rel="canonical"]')).toHaveAttribute('href', 'https://andymeier.dev/articles/personal-infrastructure')
  expect(documents).toEqual(['/', '/articles', '/articles/personal-infrastructure'])

  await page.goBack()
  await expect(page).toHaveURL('/articles?sort=updated')
  await expect(page.getByRole('combobox', { name: 'Sort by' })).toHaveText('Updated')
  await expect.poll(() => page.evaluate(() => scrollY)).toBeCloseTo(listScrollY, 0)
  await page.goBack()
  await expect(page).toHaveTitle('Andy Meier')
  await page.goForward()
  await expect(page).toHaveURL('/articles?sort=updated')
  await expect.poll(() => page.evaluate(() => scrollY)).toBeCloseTo(listScrollY, 0)
})

test('privacy navigation preserves the dark theme through native history', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('theme', 'dark'))
  await page.goto('/articles/bpc-157-elbow-research')
  await expect(page.locator('html')).toHaveClass(/dark/)
  await page.evaluate(() => { document.documentElement.dataset.testDocument = 'privacy-navigation' })

  await page.getByRole('link', { name: 'Privacy', exact: true }).click()
  await expect(page).toHaveURL('/privacy')
  await expect(page.getByRole('heading', { name: 'Privacy', exact: true })).toBeVisible()
  await expect(page).toHaveTitle('Privacy | Andy Meier')
  await expect(page.locator('link[rel="canonical"]')).toHaveAttribute('href', 'https://andymeier.dev/privacy')
  await expect(page.locator('html')).toHaveClass(/dark/)
  await expect(page.locator('html')).not.toHaveAttribute('data-test-document', 'privacy-navigation')
  await expect.poll(() => page.evaluate(() => window.scrollY)).toBe(0)
  await expect(page.getByRole('progressbar', { name: 'Article reading progress' })).toBeHidden()

  await page.goBack()
  await expect(page).toHaveURL('/articles/bpc-157-elbow-research')
  await expect(page.getByRole('heading', { name: 'BPC-157: Elbow Tendonitis Recovery', exact: true })).toBeVisible()
  await expect(page.locator('html')).toHaveClass(/dark/)

  await page.goForward()
  await expect(page).toHaveURL('/privacy')
  await expect(page.getByRole('heading', { name: 'Privacy', exact: true })).toBeVisible()
  await expect(page).toHaveTitle('Privacy | Andy Meier')
  await expect(page.locator('html')).toHaveClass(/dark/)
  await expect(page.locator('html')).not.toHaveAttribute('data-test-document', 'privacy-navigation')
})

test('modified internal-link clicks retain native new-tab behavior', async ({ page, context }) => {
  await page.goto('/', { waitUntil: 'domcontentloaded' })
  const existingPageCount = context.pages().length
  const modifier = process.platform === 'darwin' ? 'Meta' : 'Control'

  await page.locator('#nav-articles').click({ modifiers: [modifier] })

  await expect(page).toHaveURL('/')
  await expect.poll(() => context.pages().length).toBe(existingPageCount + 1)
  const openedPage = context.pages().at(-1)!
  await openedPage.waitForLoadState('domcontentloaded')
  await expect(openedPage).toHaveURL('/articles')
  await openedPage.close()
})

test('mobile navigation closes after opening the Articles page', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/', { waitUntil: 'domcontentloaded' })
  const menu = page.getByRole('menu', { name: 'Open navigation' })

  await page.getByRole('button', { name: 'Open navigation' }).click()
  await expect(menu).toBeVisible()
  await menu.getByRole('menuitem', { name: 'Articles' }).click()

  await expect(page).toHaveURL('/articles')
  await expect(menu).toBeHidden()
  await expect(page.getByRole('heading', { name: 'Articles', exact: true })).toBeVisible()

  await page.getByRole('button', { name: 'Choose theme' }).click()
  await page.getByRole('menuitemradio', { name: 'Dark' }).click()
  await expect(page.locator('html')).toHaveClass(/dark/)
  await page.getByRole('searchbox', { name: 'Search articles' }).fill('bpc')
  await expect(page).toHaveURL('/articles?search=bpc')
  await expect(page.getByRole('heading', { name: 'BPC-157: Elbow Tendonitis Recovery', exact: true })).toBeVisible()
})

test('internal links retain a full-document fallback without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ javaScriptEnabled: false })
  await context.addCookies([{
    name: 'analytics-consent',
    value: 'v1.declined.2026-08-16.0',
    url: siteBaseUrl,
    sameSite: 'Lax',
  }])
  const page = await context.newPage()

  await page.goto('/')
  await page.getByRole('link', { name: 'Articles', exact: true }).first().click()

  await expect(page).toHaveURL('/articles')
  await expect(page.getByRole('heading', { name: 'Articles', exact: true })).toBeVisible()
  await expect(page).toHaveTitle('Articles | Andy Meier')
  await page.getByRole('link', { name: 'Privacy', exact: true }).click()
  await expect(page).toHaveURL('/privacy')
  await expect(page.getByRole('heading', { name: 'Privacy', exact: true })).toBeVisible()
  await expect(page).toHaveTitle('Privacy | Andy Meier')
  await context.close()
})

test('article search, sort and filters submit together without JavaScript', async ({ browser }) => {
  const context = await browser.newContext({ javaScriptEnabled: false })
  try {
    const page = await context.newPage()
    await page.goto(`${siteBaseUrl}/articles?search=bpc&sort=updated`)
    await page.getByRole('combobox', { name: 'Tag', exact: true }).selectOption('Health')
    await page.getByRole('combobox', { name: 'Publication year' }).selectOption('2026')
    await page.getByRole('button', { name: 'Apply', exact: true }).click()
    await expect(page).toHaveURL(/\/articles\?search=bpc&tag=Health&year=2026&sort=updated$/)
    await expect(page.getByRole('heading', { name: 'BPC-157: Elbow Tendonitis Recovery', exact: true })).toBeVisible()
    await page.getByRole('link', { name: 'Clear filters', exact: true }).click()
    await expect(page).toHaveURL(/\/articles\?search=bpc&sort=updated$/)
  } finally {
    await context.close()
  }
})

test('personal infrastructure diagrams render after following a link', async ({ page }) => {
  await page.goto('/articles', { waitUntil: 'domcontentloaded' })
  await page.getByRole('link', { name: 'Personal Infrastructure', exact: true }).click()
  await expect(page).toHaveURL('/articles/personal-infrastructure')
  await expect(page.locator('.article-mermaid svg')).toHaveCount(5)
  await expect(page.locator('[data-container-view] svg')).toContainText('meiermade.com')
  await expect(page.locator('[data-container-view] svg')).toContainText('HyperDX')
  await expect(page.locator('[data-deployment-view] svg')).toContainText('Cloud SQL PostgreSQL')
  await expect(page.locator('[data-telemetry-flow] svg')).toContainText('Public receiver')
  await expect(page.locator('[data-delivery-flow] svg')).toContainText('Acceptance checks', { ignoreCase: true })
  await expect(page.locator('article')).not.toContainText('Seq')
})

test('articles index renders and opens a source-controlled article', async ({ page }) => {
  const response = await page.goto('/articles', { waitUntil: 'domcontentloaded' })

  expect(response?.status()).toBe(200)
  await expect(page.getByRole('heading', { name: 'Articles', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'F# Semantic Kernel', exact: true })).toBeVisible()

  const articleResponse = await page.goto('/articles/fsharp-semantic-kernel', { waitUntil: 'domcontentloaded' })
  expect(articleResponse?.status()).toBe(200)
  await expect(page.locator('article')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'F# Semantic Kernel', exact: true })).toBeVisible()
  await expect(page.getByText('Microsoft’s Semantic Kernel SDK', { exact: false }).first()).toBeVisible()
  await expect(page.locator('code.language-fsharp .token.keyword').first()).toBeVisible()
  await expect(page.getByRole('button', { name: 'Copy' }).first()).toBeVisible()
})

test('development environment article shows its setup and only its publication date', async ({ page }) => {
  await page.goto('/articles?sort=updated')
  const card = page.getByRole('article').filter({
    has: page.getByRole('heading', { name: 'Development Environment', exact: true }),
  })
  await expect(card.locator('time')).toHaveText(['August 11, 2026'])
  await expect(card).toContainText('Published August 11, 2026')

  const response = await page.goto('/articles/dev-env', { waitUntil: 'domcontentloaded' })

  expect(response?.status()).toBe(200)
  const articleHeader = page.getByRole('banner').filter({
    has: page.getByRole('heading', { name: 'Development Environment', exact: true }),
  })
  await expect(articleHeader.locator('time')).toHaveText(['August 11, 2026'])
  await expect(articleHeader).toContainText('Published August 11, 2026')
  await expect(page.getByRole('heading', { name: 'Pi coding agent', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'JetBrains IDEs', exact: true })).toBeVisible()
  await expect(page.getByText('Windows Subsystem for Linux', { exact: false })).toHaveCount(0)
  await expect(page.getByRole('article')).toHaveCSS('padding-bottom', '32px')
})

test('article pages keep the top navigation visible and track reading progress', async ({ page }) => {
  await page.goto('/articles', { waitUntil: 'domcontentloaded' })
  await page.getByRole('link', { name: 'Personal Infrastructure', exact: true }).click()
  await expect(page).toHaveURL('/articles/personal-infrastructure')

  const nav = page.locator('#top-nav')
  const progress = page.getByRole('progressbar', { name: 'Article reading progress' })

  await expect(nav).toHaveCSS('position', 'sticky')
  await expect(nav).toHaveCSS('top', '0px')
  await expect(nav).toHaveCSS('height', '56px')
  await expect(progress).toHaveCSS('display', 'block')
  await expect(progress).toHaveAttribute('aria-valuenow', '0')

  await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight * 0.4))
  await expect.poll(async () => Number(await progress.getAttribute('aria-valuenow'))).toBeGreaterThan(0)
  await expect(progress).toBeVisible()
  await expect.poll(async () => nav.evaluate(element => Math.round(element.getBoundingClientRect().top))).toBe(0)

  await page.locator('article').evaluate(article => {
    const articleBottom = article.getBoundingClientRect().bottom + window.scrollY
    window.scrollTo(0, articleBottom - window.innerHeight)
  })
  await expect(progress).toHaveAttribute('aria-valuenow', '100')

  await page.locator('#nav-articles').click()
  await expect(page).toHaveURL('/articles')
  await expect(nav).toHaveCSS('position', 'sticky')
  await expect(nav).toHaveCSS('top', '0px')
  await expect(progress).toBeHidden()
})

test('article search and source-controlled detail content are deterministic', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('theme', 'light'))
  await page.goto('/articles?search=semantic', { waitUntil: 'domcontentloaded' })
  await expect(page.getByRole('heading', { name: 'F# Semantic Kernel', exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Clear search' })).toBeVisible()

  const response = await page.goto('/articles/personal-infrastructure', { waitUntil: 'domcontentloaded' })
  expect(response?.status()).toBe(200)
  await expect(page.getByRole('heading', { name: 'Personal Infrastructure', exact: true }).first()).toBeVisible()
  await expect(page.getByText('DevOps', { exact: true }).first()).toBeVisible()

  await expect(page.getByRole('heading', { name: 'Architecture at a glance', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'System context', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Runtime', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Deployment', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Why Google Cloud', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Kubernetes without platform engineering', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Personal applications and agents', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Cloudflare for networking and access', exact: true })).toBeVisible()
  for (const name of ['Define a shared policy', 'Protect the HyperDX hostname', 'Route the tunnel to the private Service']) {
    await expect(page.getByRole('heading', { name, exact: true })).toBeVisible()
  }
  const accessPolicy = page.locator('pre').filter({ hasText: 'new cloudflare.ZeroTrustAccessPolicy' })
  const accessApplication = page.locator('pre').filter({ hasText: 'new cloudflare.ZeroTrustAccessApplication' })
  const tunnelRoute = page.locator('pre').filter({ hasText: 'new cloudflare.ZeroTrustTunnelCloudflaredConfig' })
  await expect(accessPolicy).toContainText("decision: 'allow'")
  await expect(accessApplication).toContainText('id: allowAdmins.id')
  await expect(accessApplication).toContainText("const hostname = 'hyperdx.example.com'")
  await expect(tunnelRoute).toContainText('audTags: [hyperdx.aud]')
  await expect(tunnelRoute).toContainText('required: true')
  await expect(tunnelRoute).toContainText('hyperdxDeployment.uiServiceUrl')
  await expect(tunnelRoute).toContainText('http_status:404')
  for (const example of [accessPolicy, accessApplication, tunnelRoute]) {
    await expect(example.locator('.token.keyword').first()).toBeVisible()
  }
  await expect(page.getByRole('heading', { name: 'OpenTelemetry and ClickStack', exact: true })).toBeVisible()
  for (const name of ['One telemetry pipeline', 'Browser visibility and privacy', 'Agents as operators']) {
    await expect(page.getByRole('heading', { name, exact: true })).toBeVisible()
  }
  const repositoryMap = page.locator('pre code.language-none')
  for (const repository of ['platform-identity/', 'platform-infrastructure/', 'environments/', 'andymeier/', 'meiermade/', 'agent/', 'skills/']) {
    await expect(repositoryMap).toContainText(repository)
  }
  await expect(repositoryMap).not.toContainText('personal-cloud/')
  const ownership = page.locator('article p').filter({ hasText: 'Each resource has one owner.' })
  await expect(ownership.locator('code')).toHaveText([
    'platform-infrastructure', 'andymeier', 'meiermade', 'agent', 'app/', 'pulumi/', 'environments', 'skills',
  ])
  await expect(ownership).toContainText('The skills repository supplies')
  await expect(page.locator('article')).toContainText('default-on analytics with an opt-out')
  await expect(page.getByRole('heading', { name: 'Pulumi and environments', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'GitHub for delivery', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'andymeier.dev', exact: true })).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'How it is organized', exact: true })).toBeVisible()
  await expect(page.getByText('The site keeps article content in source control', { exact: false })).toHaveCount(0)
  await expect(page.getByText('Benji and Minnie are my two long-running AI agents', { exact: false })).toBeVisible()
  await expect(page.getByText('Named browser and business occurrences use OpenTelemetry EventRecords', { exact: false })).toBeVisible()
  await expect(page.getByText('small, coherent set of tools with strong APIs', { exact: false })).toBeVisible()
  await expect(page.getByText('narrowly scoped viewer roles', { exact: false })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Pi coding agent', exact: true })).toHaveAttribute('href', 'https://pi.dev/')
  await expect(page.getByRole('link', { name: 'source for andymeier.dev', exact: true })).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'ClickHouse and ClickStack', exact: true })).toHaveAttribute('href', 'https://clickhouse.com/docs/use-cases/observability/clickstack/overview')
  await expect(page.locator('a[href="https://github.com/meiermade/agent"]')).toHaveCount(0)

  const diagrams = [
    { locator: page.locator('[data-system-context]'), title: 'Personal infrastructure system context' },
    { locator: page.locator('[data-container-view]'), title: 'Personal infrastructure runtime' },
    { locator: page.locator('[data-deployment-view]'), title: 'Personal infrastructure deployment' },
    { locator: page.locator('[data-telemetry-flow]'), title: 'Application and browser telemetry' },
    { locator: page.locator('[data-delivery-flow]'), title: 'Reviewed application delivery' },
  ]

  for (const diagram of diagrams) {
    await expect(diagram.locator.locator('svg')).toBeVisible()
    await expect(diagram.locator.locator('svg title')).toHaveText(diagram.title)
    await expect(diagram.locator.locator('svg desc')).not.toBeEmpty()
    await expect(diagram.locator.locator('svg')).not.toHaveAttribute('aria-roledescription', 'error')
  }

  await expect(diagrams[0].locator.locator('svg desc')).toContainText('GitHub Actions, Pulumi Cloud, Google Cloud, Cloudflare, and Google Workspace')

  for (const [name, headers] of [
    ['Browser telemetry signals', ['Signal', 'What it helps explain']],
    ['Credential lifecycles', ['Purpose', 'Credential path', 'Boundary']],
    ['Platform tradeoffs', ['Choice', 'Benefit', 'Cost accepted']],
  ] as const) {
    const table = page.getByRole('table', { name, exact: true })
    await expect(table.getByRole('columnheader')).toHaveText([...headers])
    await expect(table.getByRole('rowheader').first()).toBeVisible()
  }

  const [, , diagramWidth, diagramHeight] = (await diagrams[0].locator.locator('svg').getAttribute('viewBox'))!.split(' ').map(Number)
  expect(diagramHeight).toBeGreaterThan(diagramWidth)

  const lightDiagrams = await Promise.all(diagrams.map(diagram => diagram.locator.locator('svg').innerHTML()))
  await page.getByRole('button', { name: 'Choose theme' }).click()
  await page.getByRole('menuitemradio', { name: 'Dark' }).click()
  await expect(page.locator('html')).toHaveClass(/dark/)
  await expect.poll(async () => {
    const darkDiagrams = await Promise.all(diagrams.map(diagram => diagram.locator.locator('svg').innerHTML()))
    const haveErrors = await Promise.all(diagrams.map(diagram => diagram.locator.locator('svg').getAttribute('aria-roledescription')))
    return haveErrors.every(role => role !== 'error') && darkDiagrams.every((svg, index) => svg !== lightDiagrams[index])
  }).toBe(true)

  for (const diagram of diagrams) {
    await expect(diagram.locator.locator('svg title')).toHaveText(diagram.title)
  }

  for (const excludedTopic of ['Meier Made Platform', 'Seq', 'Dual-exports', 'personal-cloud/', 'Auth0', 'Dagster', 'Airbyte', 'Metabase', 'Raspberry Pi', 'Penpot', 'Redis', 'Memorystore']) {
    await expect(page.getByText(excludedTopic, { exact: false })).toHaveCount(0)
  }
})

test('article tag badges open a fresh browse by tag from cards and details', async ({ page }) => {
  const articles = '/articles'
  const tagged = `${articles}?tag=Athleneum`
  const blenderTitle = 'Generating realistic images with Blender and OpenAI'
  await page.goto(`${articles}?search=Blender&year=2026&sort=updated`)
  const card = page.getByRole('article').filter({ has: page.getByRole('heading', { name: blenderTitle }) })
  await card.getByRole('link', { name: 'Athleneum', exact: true }).press('Enter')
  await expect(page).toHaveURL(tagged)
  await expect(page.getByRole('button', { name: 'Tag filter values' })).toHaveText('Athleneum')
  await expect(page.getByRole('article')).toHaveCount(2)

  await card.getByRole('link', { name: blenderTitle }).click()
  await expect(page.getByRole('heading', { name: blenderTitle, exact: true })).toBeVisible()
  await page.getByRole('banner').getByRole('link', { name: 'Athleneum', exact: true }).click()
  await expect(page).toHaveURL(tagged)
  await expect(page.getByRole('button', { name: 'Tag filter values' })).toHaveText('Athleneum')
})

test('article filter chips open from Add filter and support keyboard selection', async ({ page }) => {
  await page.goto('/articles?search=bpc')
  const add = page.getByRole('button', { name: 'Add filter', exact: true })
  await add.press('Enter')
  await expect(page.getByRole('menuitem', { name: 'Tag', exact: true })).toBeFocused()
  await page.keyboard.press('Enter')

  const tag = page.getByRole('group', { name: 'Tag filter', exact: true })
  const value = tag.getByRole('button', { name: 'Tag filter values' })
  const health = tag.getByRole('menuitem', { name: 'Health', exact: true })
  await expect(value).toHaveText('Any')
  await expect(tag.getByRole('menu')).toBeVisible()
  await expect(page).toHaveURL('/articles?search=bpc')
  await page.keyboard.press('Escape')
  await expect(tag.getByRole('menu')).toBeHidden()
  await expect(value).toBeFocused()
  await value.press('ArrowDown')
  await page.keyboard.type('Health')
  await expect(health).toBeFocused()
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL('/articles?search=bpc&tag=Health')
  await expect(value).toHaveText('Health')
  await expect(tag.getByRole('menu')).toBeHidden()
  await expect(value).toBeFocused()

  await add.click()
  await expect(page.getByRole('menuitem', { name: 'Tag', exact: true })).toBeHidden()
  await page.getByRole('menuitem', { name: 'Publication year', exact: true }).click()
  await expect(add).toBeDisabled()
  await page.getByRole('menuitem', { name: '2026', exact: true }).click()
  await expect(page).toHaveURL('/articles?search=bpc&tag=Health&year=2026')
  await expect(page.getByRole('heading', { name: 'BPC-157: Elbow Tendonitis Recovery', exact: true })).toBeVisible()
  await tag.getByRole('link', { name: 'Remove tag filter' }).click()
  await expect(page).toHaveURL('/articles?search=bpc&year=2026')
  await expect(tag).toBeHidden()
  await expect(add).toBeFocused()
})

test('article sort preserves search and filters without changing publication dates', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/articles?search=Athleneum&year=2026')

  const cards = page.getByRole('article')
  const titles = cards.getByRole('heading', { level: 2 })
  const sort = page.getByRole('combobox', { name: 'Sort by' })
  await expect(sort).toHaveText('Published')
  await expect(titles.first()).toHaveText('Generating realistic images with Blender and OpenAI')

  await sort.press('Enter')
  await expect(page.getByRole('option', { name: 'Published' })).toHaveAttribute('aria-selected', 'true')
  await sort.press('ArrowDown')
  await sort.press('Enter')
  await expect(page).toHaveURL('/articles?search=Athleneum&year=2026&sort=updated')
  await expect(sort).toHaveText('Updated')
  await expect(sort).toBeFocused()
  await expect(titles.first()).toHaveText('Why I’m building Athleneum')
  const updatedPost = cards.first()
  await expect(updatedPost).toContainText('Published November 19, 2026')
  await expect(updatedPost).toContainText('Updated November 20, 2026')

  const search = page.getByRole('searchbox', { name: 'Search articles' })
  await expect(page.getByRole('button', { name: 'Search', exact: true })).toHaveCount(0)
  const historyLength = await page.evaluate(() => history.length)
  await search.fill('not a matching article')
  await expect(page.getByText('No articles found', { exact: true })).toBeVisible()
  await search.fill('Athleneum')
  await expect(page).toHaveURL('/articles?search=Athleneum&year=2026&sort=updated')
  await expect(search).toBeFocused()
  await expect(search).toHaveCSS('box-shadow', 'none')
  const searchGroup = page.getByRole('group', { name: 'Article search', exact: true })
  await expect(searchGroup).toHaveCSS('outline-style', 'solid')
  await expect(titles).toHaveCount(2)
  expect(await page.evaluate(() => history.length)).toBe(historyLength)
  await page.reload()
  await expect(search).toHaveValue('Athleneum')
  await expect(sort).toHaveText('Updated')
  await page.getByRole('button', { name: 'Add filter' }).click()
  await page.getByRole('menuitem', { name: 'Tag', exact: true }).click()
  await page.getByRole('menuitem', { name: 'Athleneum', exact: true }).click()
  await expect(page).toHaveURL('/articles?search=Athleneum&tag=Athleneum&year=2026&sort=updated')
  const clearFilters = page.getByRole('button', { name: 'Clear filters', exact: true })
  await clearFilters.press('Enter')
  await expect(page).toHaveURL('/articles?search=Athleneum&sort=updated')
  await expect(clearFilters).toBeHidden()
  await expect(page.getByRole('button', { name: 'Add filter', exact: true })).toBeFocused()
  expect(await page.evaluate(() => history.length)).toBe(historyLength)

  await sort.click()
  await page.getByRole('option', { name: 'Published' }).click()
  await expect(page).toHaveURL('/articles?search=Athleneum')
  await expect(titles.first()).toHaveText('Generating realistic images with Blender and OpenAI')
  const originalPost = cards.first()
  await expect(originalPost).toContainText('Published November 19, 2026')
  await expect(originalPost).not.toContainText('Updated')
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBe(390)
})

test('shared navigation menus support keyboard focus and persistent theme selection', async ({ page }) => {
  await page.goto('/', { waitUntil: 'domcontentloaded' })

  const themeButton = page.getByRole('button', { name: 'Choose theme' })
  const themePanel = page.getByRole('menu', { name: 'Choose theme' })
  await themeButton.focus()
  await themeButton.press('Enter')
  await expect(themePanel).toBeVisible()
  await expect(page.getByRole('menuitemradio', { name: 'Light' })).toBeFocused()
  await page.keyboard.press('ArrowDown')
  await expect(page.getByRole('menuitemradio', { name: 'Dark' })).toBeFocused()
  await page.keyboard.press('Enter')
  await expect(themePanel).toBeHidden()
  await expect(themeButton).toBeFocused()
  await expect(page.locator('html')).toHaveClass(/dark/)
  await page.reload()
  await expect(page.locator('html')).toHaveClass(/dark/)
  await themeButton.click()
  await expect(page.getByRole('menuitemradio', { name: 'Dark' })).toHaveAttribute('aria-checked', 'true')
  await page.keyboard.press('Escape')

  await page.setViewportSize({ width: 390, height: 844 })
  const navigationButton = page.getByRole('button', { name: 'Open navigation' })
  const navigationPanel = page.getByRole('menu', { name: 'Open navigation' })
  await navigationButton.focus()
  await navigationButton.press('Space')
  await expect(navigationPanel).toBeVisible()
  await expect(navigationPanel.getByRole('menuitem', { name: 'Articles' })).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(navigationPanel).toBeHidden()
  await expect(navigationButton).toBeFocused()
})

test('privacy page explains current regional analytics controls', async ({ page }) => {
  const response = await page.goto('/privacy', { waitUntil: 'domcontentloaded' })

  expect(response?.status()).toBe(200)
  await expect(page.getByRole('heading', { name: 'Privacy', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Browser analytics', exact: true })).toBeVisible()
  await expect(page.getByText('In locations where consent is required', { exact: false })).toBeVisible()
  await expect(page.getByText('Analytics settings control in the footer', { exact: false })).toBeVisible()
  await expect(page.getByText('Google Ads', { exact: false })).toHaveCount(0)
  await expect(page.getByText('LinkedIn Insight Tag', { exact: false })).toHaveCount(0)
})

test('policy check exposes only whether the trusted regional mode matches', async ({ request }) => {
  test.skip(isRemote, 'Simulated country headers are trusted only by the local origin.')
  const us = await request.get('/privacy/policy-check/default-on', { headers: { 'CF-IPCountry': 'US' } })
  const strict = await request.get('/privacy/policy-check/opt-in', { headers: { 'CF-IPCountry': 'DE' } })
  const mismatch = await request.get('/privacy/policy-check/opt-in', { headers: { 'CF-IPCountry': 'US' } })
  const unsupported = await request.get('/privacy/policy-check/unsupported', { headers: { 'CF-IPCountry': 'US' } })

  expect(us.status()).toBe(200)
  expect(strict.status()).toBe(200)
  expect(mismatch.status()).toBe(409)
  expect(unsupported.status()).toBe(400)
  expect(us.headers()['cache-control']).toBe('no-store')
})

test('starts limited analytics by default for US visitors without showing the banner', async ({ page }) => {
  test.skip(isRemote, 'Simulated country headers are trusted only by the local origin.')
  await page.context().clearCookies()
  await page.setExtraHTTPHeaders({ 'CF-IPCountry': 'US' })
  const otlpRequests: string[] = []
  await page.route(`${otelEndpoint}/**`, async route => {
    otlpRequests.push(route.request().url())
    await route.fulfill({ status: 200, contentType: 'application/x-protobuf', body: Buffer.alloc(0) })
  })

  await page.goto('/', { waitUntil: 'domcontentloaded' })

  await expect(page.getByRole('dialog', { name: 'Analytics settings' })).toBeHidden()
  await expect(page.locator('#privacy-controls')).toHaveAttribute('data-analytics-mode', 'default-on')
  await expect.poll(() => page.evaluate(() => sessionStorage.getItem('opentelemetry-session-id'))).not.toBeNull()
  await expect.poll(() => otlpRequests.length).toBeGreaterThan(0)
  expect((await page.context().cookies()).find(cookie => cookie.name === 'analytics-consent')).toBeUndefined()
})

test('requires consent and defers telemetry for strict and unknown locations', async ({ page }) => {
  test.skip(isRemote, 'Simulated country headers are trusted only by the local origin.')
  for (const countryCode of ['DE', 'CA', 'XX', 'T1']) {
    await page.context().clearCookies()
    await page.setExtraHTTPHeaders({ 'CF-IPCountry': countryCode })
    const telemetryRequests: string[] = []
    page.on('request', request => {
      if (isTelemetryScriptRequest(request.url())) telemetryRequests.push(request.url())
    })

    await page.goto('/', { waitUntil: 'domcontentloaded' })

    await expect(page.getByRole('dialog', { name: 'Optional analytics' })).toBeVisible()
    await expect(page.locator('#privacy-controls')).toHaveAttribute('data-analytics-mode', 'opt-in')
    expect(await page.evaluate(() => sessionStorage.getItem('opentelemetry-session-id'))).toBeNull()
    expect(await page.evaluate(() => sessionStorage.getItem('opentelemetry-traffic-attribution'))).toBeNull()
    expect(telemetryRequests).toEqual([])
  }
})

test('preserves an explicit decline in a default-on US region', async ({ page }) => {
  test.skip(isRemote, 'Simulated country headers are trusted only by the local origin.')
  await page.setExtraHTTPHeaders({ 'CF-IPCountry': 'US' })
  const otlpRequests: string[] = []
  await page.route(`${otelEndpoint}/**`, async route => {
    otlpRequests.push(route.request().url())
    await route.fulfill({ status: 200, contentType: 'application/x-protobuf', body: Buffer.alloc(0) })
  })

  await page.goto('/', { waitUntil: 'domcontentloaded' })

  await expect(page.getByRole('dialog', { name: 'Analytics settings' })).toBeHidden()
  expect(await page.evaluate(() => sessionStorage.getItem('opentelemetry-session-id'))).toBeNull()
  expect(otlpRequests).toEqual([])
})

test('deployed site enforces its Cloudflare-resolved regional policy', async ({ page }) => {
  test.skip(!isRemote, 'Production policy verification runs only through public Cloudflare.')
  if (expectedAnalyticsMode !== 'default-on' && expectedAnalyticsMode !== 'opt-in') {
    throw new Error('E2E_EXPECTED_ANALYTICS_MODE must be default-on or opt-in for deployed policy verification.')
  }
  await page.context().clearCookies()
  const otlpRequests: string[] = []
  const telemetryScripts: string[] = []
  page.on('request', request => {
    if (isTelemetryScriptRequest(request.url())) telemetryScripts.push(request.url())
  })
  await page.route(`${otelEndpoint}/**`, async route => {
    otlpRequests.push(route.request().url())
    await route.fulfill({ status: 200, contentType: 'application/x-protobuf', body: Buffer.alloc(0) })
  })

  await page.goto('/', { waitUntil: 'domcontentloaded' })

  const mode = await page.locator('#privacy-controls').getAttribute('data-analytics-mode')
  expect(mode).toBe(expectedAnalyticsMode)
  if (expectedAnalyticsMode === 'default-on') {
    await expect(page.getByRole('dialog', { name: 'Analytics settings' })).toBeHidden()
    await expect.poll(() => telemetryScripts.length).toBeGreaterThan(0)
    await expect.poll(() => page.evaluate(() => sessionStorage.getItem('opentelemetry-session-id'))).not.toBeNull()
    await expect.poll(() => otlpRequests.length).toBeGreaterThan(0)
  } else {
    await expect(page.getByRole('dialog', { name: 'Optional analytics' })).toBeVisible()
    expect(await page.evaluate(() => sessionStorage.getItem('opentelemetry-session-id'))).toBeNull()
    expect(await page.evaluate(() => sessionStorage.getItem('opentelemetry-traffic-attribution'))).toBeNull()
    expect(telemetryScripts).toEqual([])
    expect(otlpRequests).toEqual([])
  }
})

test('consent endpoint honors the trusted forwarded scheme', async ({ request }) => {
  test.skip(isRemote, 'Consent submissions run only against the local candidate.')
  const origin = new URL(siteBaseUrl)
  origin.protocol = 'https:'
  const response = await request.post('/privacy/consent', {
    headers: {
      'Content-Type': 'application/json',
      'Origin': origin.origin,
      'Sec-Fetch-Site': 'same-origin',
      'X-Forwarded-Proto': 'https',
    },
    data: { analytics: 'declined' },
  })

  expect(response.status()).toBe(204)
})

test('ignores a legacy local analytics choice and asks again', async ({ page }) => {
  test.skip(isRemote, 'The fallback policy requires a controlled local country header.')
  await page.context().clearCookies()
  await page.setExtraHTTPHeaders({ 'CF-IPCountry': 'DE' })
  await page.addInitScript(() => localStorage.setItem('analytics-consent', 'accepted'))
  const consentRequests: string[] = []
  const otlpRequests: string[] = []
  page.on('request', request => {
    if (request.url().endsWith('/privacy/consent')) consentRequests.push(request.url())
  })
  await page.route(`${otelEndpoint}/**`, async route => {
    otlpRequests.push(route.request().url())
    await route.fulfill({ status: 200, contentType: 'application/x-protobuf', body: Buffer.alloc(0) })
  })

  await page.goto('/articles/personal-infrastructure?utm_source=x&utm_medium=organic-social', { waitUntil: 'domcontentloaded' })
  await expect(page.getByRole('dialog', { name: 'Optional analytics' })).toBeVisible()
  await page.waitForTimeout(500)

  expect(consentRequests).toEqual([])
  expect(otlpRequests).toEqual([])
  expect((await page.context().cookies()).find(cookie => cookie.name === 'analytics-consent')).toBeUndefined()
})

test('invalid consent cookies fail closed and keep the controls usable', async ({ page }) => {
  test.skip(isRemote, 'The fallback policy requires a controlled local country header.')
  await page.setExtraHTTPHeaders({ 'CF-IPCountry': 'DE' })
  for (const value of ['%', 'v1.accepted.2025-01-01.0']) {
    await page.context().clearCookies()
    await page.context().addCookies([{ name: 'analytics-consent', value, url: siteBaseUrl, sameSite: 'Lax' }])
    await page.goto('/', { waitUntil: 'domcontentloaded' })

    await expect(page.getByRole('dialog', { name: 'Optional analytics' })).toBeVisible()
    const consentResponse = page.waitForResponse(response =>
      response.url().endsWith('/privacy/consent') && response.request().method() === 'POST',
    )
    await page.getByRole('button', { name: 'Accept analytics' }).click()
    expect((await consentResponse).status()).toBe(204)
  }
})

test('analytics choices keep mobile visual and keyboard order aligned', async ({ page }) => {
  test.skip(isRemote, 'The fallback policy requires a controlled local country header.')
  await page.context().clearCookies()
  await page.setExtraHTTPHeaders({ 'CF-IPCountry': 'DE' })
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/', { waitUntil: 'domcontentloaded' })

  const decline = page.getByRole('button', { name: 'Decline analytics' })
  const accept = page.getByRole('button', { name: 'Accept analytics' })
  const declineBox = await decline.boundingBox()
  const acceptBox = await accept.boundingBox()
  expect(declineBox?.y).toBeLessThan(acceptBox?.y ?? 0)
  expect(await decline.getAttribute('class')).toBe(await accept.getAttribute('class'))

  const settings = page.getByRole('button', { name: 'Analytics settings' })
  await settings.focus()
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'Optional analytics' })).toBeFocused()
  await page.keyboard.press('Tab')
  await expect(page.getByRole('link', { name: 'privacy page' })).toBeFocused()
  await page.keyboard.press('Tab')
  await expect(decline).toBeFocused()
  await page.keyboard.press('Tab')
  await expect(accept).toBeFocused()
})

test('shared consent buttons disable while saving and recover after a failed save', async ({ page }) => {
  test.skip(isRemote, 'Consent failure injection is local only.')
  await page.goto('/')
  const settings = page.getByRole('button', { name: 'Analytics settings' })
  const decline = page.getByRole('button', { name: 'Decline analytics' })
  const accept = page.getByRole('button', { name: 'Accept analytics' })
  let release!: () => void
  const pendingSave = new Promise<void>(resolve => { release = resolve })
  await page.route('**/privacy/consent', async route => {
    await pendingSave
    await route.fulfill({ status: 500 })
  })
  await settings.click()
  await decline.click()
  try {
    await expect(decline).toBeDisabled()
    await expect(accept).toBeDisabled()
  } finally {
    release()
  }
  await expect(page.getByText('We could not save your analytics preference. Please try again.')).toBeVisible()
  await expect(decline).toBeEnabled()
  await expect(accept).toBeEnabled()
  await page.unroute('**/privacy/consent')
  await accept.click()
  await expect(page.getByRole('dialog', { name: 'Optional analytics' })).toBeHidden()
  await expect(settings).toBeFocused()
})

test('browser telemetry starts only after analytics consent', async ({ page }) => {
  test.skip(isRemote, 'Changing analytics consent runs only against the local candidate.')
  const advertisingRequests: string[] = []
  const telemetryScripts: string[] = []
  const otlpRequests: string[] = []
  const otlpBodies: Buffer[] = []
  page.on('request', request => {
    const hostname = new URL(request.url()).hostname
    if (isTelemetryScriptRequest(request.url())) telemetryScripts.push(request.url())
    if (
      hostname === 'www.googletagmanager.com'
      || hostname === 'google-analytics.com'
      || hostname.endsWith('.google-analytics.com')
      || hostname === 'snap.licdn.com'
    ) advertisingRequests.push(request.url())
  })
  await page.route(`${otelEndpoint}/**`, async route => {
    otlpRequests.push(route.request().url())
    const body = route.request().postDataBuffer()
    if (body) otlpBodies.push(body)
    await route.fulfill({ status: 200, contentType: 'application/x-protobuf', body: Buffer.alloc(0) })
  })
  await page.goto('/?utm_source=linkedin&utm_medium=organic-social&utm_campaign=personal-infrastructure&utm_content=post-01&email=private%40example.com', { waitUntil: 'domcontentloaded' })
  expect(otlpRequests).toEqual([])
  expect(telemetryScripts).toEqual([])
  expect(await page.evaluate(() => sessionStorage.getItem('opentelemetry-session-id'))).toBeNull()
  expect(await page.evaluate(() => sessionStorage.getItem('opentelemetry-traffic-attribution'))).toBeNull()

  await page.getByRole('link', { name: 'Articles', exact: true }).first().click()
  await expect(page).toHaveURL('/articles')
  await page.getByRole('link', { name: 'Personal Infrastructure', exact: true }).click()
  await expect(page).toHaveURL('/articles/personal-infrastructure')
  expect(otlpRequests).toEqual([])

  // Before consent, attribution stays in the landing document and isn't persisted across pages.
  await page.goBack()
  await page.goBack()
  await expect(page).toHaveURL(/utm_source=linkedin/)
  await page.getByRole('button', { name: 'Analytics settings' }).click()
  const consentResponse = page.waitForResponse(response =>
    response.url().endsWith('/privacy/consent') && response.request().method() === 'POST',
  )
  await page.getByRole('button', { name: 'Accept analytics' }).click()
  expect((await consentResponse).status()).toBe(204)
  expect(await page.evaluate(() =>
    !('setAnalyticsConsent' in window) && !('loadOpenTelemetry' in window) && !('disableOpenTelemetry' in window),
  )).toBe(true)
  await expect.poll(async () =>
    (await page.context().cookies()).find(cookie => cookie.name === 'analytics-consent')?.value,
  ).toMatch(/^v1[.]accepted[.]2026-08-16[.]\d+$/)
  expect(await page.evaluate(() => localStorage.getItem('analytics-consent'))).toBeNull()

  await expect.poll(() => telemetryScripts.length).toBeGreaterThan(0)
  await expect.poll(() => otlpRequests.length).toBeGreaterThan(0)
  expect(otlpBodies.some(body => body.includes(Buffer.from('browser.web_vital')))).toBe(false)
  await page.locator('#nav-articles').click()
  await page.getByRole('link', { name: 'Personal Infrastructure', exact: true }).click()
  await expect(page).toHaveURL('/articles/personal-infrastructure')
  await expect.poll(() =>
    otlpBodies.some(body => body.includes(Buffer.from('com.meiermade.content.article_opened'))),
  ).toBe(true)
  expect(otlpBodies.some(body => body.includes(Buffer.from('com.meiermade.traffic.source')))).toBe(true)
  expect(otlpBodies.some(body => body.includes(Buffer.from('linkedin')))).toBe(true)
  expect(otlpBodies.some(body => body.includes(Buffer.from('personal-infrastructure')))).toBe(true)
  expect(otlpBodies.some(body => body.includes(Buffer.from('private@example.com')))).toBe(false)
  await page.evaluate(() => window.scrollTo(0, document.body.scrollHeight))
  await expect.poll(() =>
    otlpBodies.some(body => body.includes(Buffer.from('com.meiermade.content.article_completed'))),
  ).toBe(true)
  expect(Buffer.concat(otlpBodies).toString().split('com.meiermade.content.article_opened')).toHaveLength(2)
  expect(otlpRequests.every(url => url === `${otelEndpoint}/v1/logs` || url === `${otelEndpoint}/v1/traces`)).toBe(true)
  expect(advertisingRequests).toEqual([])
  const firstSessionId = await page.evaluate(() => sessionStorage.getItem('opentelemetry-session-id'))
  expect(firstSessionId).not.toBeNull()

  otlpBodies.length = 0
  await page.goto('/articles/dev-env', { waitUntil: 'domcontentloaded' })
  await expect.poll(() =>
    otlpBodies.some(body => body.includes(Buffer.from('com.meiermade.content.article_opened'))),
  ).toBe(true)
  expect(await page.evaluate(() => sessionStorage.getItem('opentelemetry-session-id'))).toBe(firstSessionId)
  expect(otlpBodies.some(body => body.includes(Buffer.from('linkedin')))).toBe(true)
  expect(otlpBodies.some(body => body.includes(Buffer.from('personal-infrastructure')))).toBe(true)
  expect(otlpBodies.some(body => body.includes(Buffer.from('direct')))).toBe(false)

  otlpBodies.length = 0
  await page.reload({ waitUntil: 'domcontentloaded' })
  await expect.poll(() =>
    otlpBodies.some(body => body.includes(Buffer.from('browser.web_vital'))),
  ).toBe(true)

  await page.getByRole('button', { name: 'Analytics settings' }).click()
  const declineResponse = page.waitForResponse(response =>
    response.url().endsWith('/privacy/consent') && response.request().method() === 'POST',
  )
  await page.getByRole('button', { name: 'Decline analytics' }).click()
  expect((await declineResponse).status()).toBe(204)
  await expect.poll(async () =>
    (await page.context().cookies()).find(cookie => cookie.name === 'analytics-consent')?.value,
  ).toMatch(/^v1[.]declined[.]2026-08-16[.]\d+$/)
  await expect.poll(() => page.evaluate(() => sessionStorage.getItem('opentelemetry-session-id'))).toBeNull()

  otlpRequests.length = 0
  otlpBodies.length = 0
  await page.getByRole('link', { name: 'Articles', exact: true }).last().click()
  await expect(page).toHaveURL('/articles')
  await page.reload({ waitUntil: 'domcontentloaded' })
  await page.waitForTimeout(1500)

  expect(otlpRequests).toEqual([])
  expect(otlpBodies).toEqual([])
  expect(await page.evaluate(() => sessionStorage.getItem('opentelemetry-session-id'))).toBeNull()
  expect(await page.evaluate(() => sessionStorage.getItem('opentelemetry-traffic-attribution'))).toBeNull()
})

test('legacy company paths permanently redirect to Meier Made', async ({ request }) => {
  for (const path of ['/services', '/projects']) {
    const response = await request.get(path, { maxRedirects: 0 })
    expect([301, 308], `${path} permanent redirect status`).toContain(response.status())
    expect(response.headers().location).toBe(`https://meiermade.com${path}`)
  }
})

test('articles remain usable at a mobile viewport', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/articles', { waitUntil: 'domcontentloaded' })

  await expect(page.getByRole('heading', { name: 'Articles', exact: true })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true)

  for (const article of [
    { path: '/articles/personal-infrastructure', title: 'Personal Infrastructure' },
    { path: '/articles/dev-env', title: 'Development Environment' },
  ]) {
    await page.goto(article.path, { waitUntil: 'domcontentloaded' })
    await expect(page.getByRole('heading', { name: article.title, exact: true })).toBeVisible()
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true)

    if (article.path === '/articles/personal-infrastructure') {
      for (const selector of ['[data-system-context]', '[data-container-view]', '[data-deployment-view]', '[data-telemetry-flow]']) {
        const diagram = page.locator(selector)
        await expect(diagram.locator('svg')).toBeVisible()
        await expect(diagram.getByText('Scroll horizontally to see the complete diagram.')).toBeVisible()
        expect(await diagram.evaluate(element => element.scrollWidth > element.clientWidth)).toBe(true)
        expect(await diagram.evaluate(element => element.scrollLeft > 0)).toBe(true)
      }
      await expect(page.locator('[data-delivery-flow] svg')).toBeVisible()
      expect(await page.locator('[data-delivery-flow]').evaluate(element => element.scrollWidth <= element.clientWidth)).toBe(true)
      for (const name of ['Browser telemetry signals', 'Credential lifecycles', 'Platform tradeoffs']) {
        const region = page.getByRole('region', { name, exact: true })
        await region.scrollIntoViewIfNeeded()
        await region.focus()
        expect(await region.evaluate(element => element.scrollWidth > element.clientWidth)).toBe(true)
        await region.press('ArrowRight')
        await expect.poll(() => region.evaluate(element => element.scrollLeft)).toBeGreaterThan(0)
        await expect(region.getByRole('table', { name, exact: true })).toBeVisible()
      }
    }
  }
})
