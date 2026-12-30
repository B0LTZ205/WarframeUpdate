/*  ═══════════════════════════════════════════
    WARFRAME TRACKER — CLIENT SCRIPT
    ═══════════════════════════════════════════ */
let dashboardRefreshing = false;
let nextRefreshAt = 0;
const REFRESH_RETRY_MS = 30 * 1000;
// ── Server Clock ──────────────────────────────────────────
function updateServerTime() {
    const el = document.getElementById('server-time');
    if (!el) return;
    const now = new Date();
    const h = String(now.getUTCHours()).padStart(2, '0');
    const m = String(now.getUTCMinutes()).padStart(2, '0');
    const s = String(now.getUTCSeconds()).padStart(2, '0');
    el.textContent = `${h}:${m}:${s} UTC`;
}

// ── Countdown Timers ──────────────────────────────────────
function formatRemaining(ms) {
    if (ms <= 0) return '00:00:00';
    const totalSec = Math.floor(ms / 1000);
    const d = Math.floor(totalSec / 86400);
    const h = Math.floor((totalSec % 86400) / 3600);
    const m = Math.floor((totalSec % 3600) / 60);
    const s = totalSec % 60;

    if (d > 0) return `${d}d ${String(h).padStart(2, '0')}h ${String(m).padStart(2, '0')}m`;
    return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`;
}

function tickCountdowns() {
    const now = Date.now();

    document.querySelectorAll('.countdown[data-expiry]').forEach(el => {
        const remaining = new Date(el.dataset.expiry).getTime() - now;
        if (Number.isNaN(remaining)) {
            el.textContent = '--';
            return;
        }
        el.textContent = remaining > 0 ? formatRemaining(remaining) : 'UPDATING...';
        // Turn red when under 30 minutes
        el.classList.toggle('urgent', remaining > 0 && remaining < 30 * 60 * 1000);
    });
}

// Fetch new data once any timer runs out. The server may still hold the old data for a
// little while, so keep retrying at a gentle pace until nothing on the page is expired.
function refreshIfExpired() {
    const now = Date.now();
    if (dashboardRefreshing || now < nextRefreshAt) return;

    const expired = Array.from(document.querySelectorAll('.countdown[data-expiry], .cycle-timer[data-expiry]'))
        .some(el => new Date(el.dataset.expiry).getTime() <= now);
    if (!expired) return;

    dashboardRefreshing = true;
    refreshDashboardData().finally(() => {
        dashboardRefreshing = false;
        nextRefreshAt = Date.now() + REFRESH_RETRY_MS;
    });
}

// ── Refresh Dashboard Data (Full Page Update) ────────────
async function refreshDashboardData() {
    try {
        const response = await fetch(window.location.href, {
            method: 'GET',
            headers: {
                'Accept': 'text/html'
            }
        });

        if (!response.ok) {
            console.error('[Dashboard] HTTP error:', response.status);
            return;
        }

        const html = await response.text();
        
        // Parse the new HTML
        const parser = new DOMParser();
        const newDoc = parser.parseFromString(html, 'text/html');
        
        // Update dashboard content
        const newDashboard = newDoc.querySelector('.dashboard');
        const currentDashboard = document.querySelector('.dashboard');
        
        if (newDashboard && currentDashboard) {
            const activeTab = document.querySelector('.fissure-tab.active')?.dataset.tab;
            currentDashboard.innerHTML = newDashboard.innerHTML;
            
            // Keep the fissure tab the user was looking at
            if (activeTab) showFissureTab(activeTab);

            const newStatus = newDoc.querySelector('.header-status');
            const currentStatus = document.querySelector('.header-status');
            if (newStatus && currentStatus) {
                currentStatus.innerHTML = newStatus.innerHTML;
            }

            // Update world state bar if it exists
            const newWorldState = newDoc.querySelector('.world-state-bar');
            const currentWorldState = document.querySelector('.world-state-bar');
            if (newWorldState && currentWorldState) {
                currentWorldState.innerHTML = newWorldState.innerHTML;
            }
            
            // Re-init animations on new cards
            initAnimations();
            initNavHighlight();
            
            // Trigger immediate countdown update
            tickCountdowns();
            tickCycleTimers();
            
        }
    } catch (error) {
        console.error('[Dashboard] Refresh failed:', error);
    }
}

// ── Cycle Timers ─────────────────────────────────────────
function tickCycleTimers() {
    const now = Date.now();
    document.querySelectorAll('.cycle-timer[data-expiry]').forEach(el => {
        const expiry = new Date(el.dataset.expiry).getTime();
        const remaining = expiry - now;
        if (remaining >= 1000) {
            const totalSec = Math.floor(remaining / 1000);
            const m = Math.floor(totalSec / 60);
            const s = totalSec % 60;
            el.textContent = `${m}:${String(s).padStart(2, '0')}`;
        } else {
            el.textContent = 'ENDING...';
        }
    });
}

// ── Last Updated Timestamp ───────────────────────────────
function setUpdateTime() {
    const el = document.getElementById('update-time');
    if (!el) return;
    const now = new Date();
    el.textContent = now.toLocaleTimeString();
}

// ── Staggered Card Entrance ──────────────────────────────
function initAnimations() {
    const cards = document.querySelectorAll('.card');
    cards.forEach((card, i) => {
        card.style.animationDelay = `${0.05 * i}s`;
    });
}

// ── Smooth Nav Highlight ─────────────────────────────────
let navObserver = null;
function initNavHighlight() {
    if (navObserver) navObserver.disconnect();
    const sections = document.querySelectorAll('section[id]');
    const navLinks = document.querySelectorAll('.nav-link');

    navObserver = new IntersectionObserver(entries => {
        entries.forEach(entry => {
            if (entry.isIntersecting) {
                navLinks.forEach(link => {
                    link.style.color = '';
                    link.style.borderColor = '';
                    link.style.background = '';
                });
                const active = document.querySelector(`.nav-link[href$="#${entry.target.id}"]`);
                if (active) {
                    active.style.color = 'var(--accent)';
                    active.style.borderColor = 'var(--accent-dim)';
                    active.style.background = 'var(--accent-glow)';
                }
            }
        });
    }, { threshold: 0.3 });

    sections.forEach(s => navObserver.observe(s));
}


// ── Fissure Tabs (Normal / Steel Path) ───────────────────
function showFissureTab(name) {
    document.querySelectorAll('.fissure-tab').forEach(t => {
        t.classList.toggle('active', t.dataset.tab === name);
    });
    document.querySelectorAll('.fissure-panel').forEach(panel => {
        panel.style.display = panel.id === 'panel-' + name ? '' : 'none';
    });
}

// Listen on the document so tabs keep working after the dashboard is replaced
function initFissureTabs() {
    document.addEventListener('click', e => {
        const tab = e.target.closest('.fissure-tab');
        if (tab) showFissureTab(tab.dataset.tab);
    });
}

// ── Mobile Menu ──────────────────────────────────────────
function initMobileMenu() {
    const toggle = document.querySelector('.menu-toggle');
    const header = document.querySelector('.header-inner');
    if (!toggle || !header) return;

    const setOpen = open => {
        header.classList.toggle('nav-open', open);
        toggle.setAttribute('aria-expanded', String(open));
    };

    toggle.addEventListener('click', () => setOpen(!header.classList.contains('nav-open')));
    header.querySelectorAll('.header-nav .nav-link').forEach(link => {
        link.addEventListener('click', () => setOpen(false));
    });
}

// ── Init ─────────────────────────────────────────────────
document.addEventListener('DOMContentLoaded', () => {
    // Run immediately
    updateServerTime();
    tickCountdowns();
    tickCycleTimers();
    setUpdateTime();
    initAnimations();
    initNavHighlight();
    initFissureTabs();
    initMobileMenu();

    // Tick every second
    setInterval(() => {
        updateServerTime();
        tickCountdowns();
        tickCycleTimers();
        refreshIfExpired();
    }, 1000);
});
