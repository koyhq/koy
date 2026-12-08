// 2.5D derinlik paralaksı:
// 1) Kaydırmada hayalet sayı ve (CSS Scroll-Driven Animations yoksa) sahne arka planları hafifçe kayar.
// 2) Masaüstünde (fine pointer) sahne içindeki fare hareketine karşıt yumuşak bir derinlik kayması eklenir.
// Ekran dışındayken ya da hareket azaltma açıkken hiçbir dinleyici çalışmaz.
export function initParallax() {
  if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;

  const supportsScrollDriven = CSS.supports('(animation-timeline: view()) and (animation-range: entry)');
  const ghostItems = [...document.querySelectorAll('[data-parallax]')].map((el) => ({
    el, host: el.parentElement, visible: false, prop: '--py', travel: -90,
  }));
  const bgItems = supportsScrollDriven
    ? []
    : [...document.querySelectorAll('[data-parallax-bg]')].map((el) => ({
        el, host: el.closest('section, footer, .scene') || el.parentElement, visible: false, prop: '--sy', travel: 56,
      }));
  const scrollItems = [...ghostItems, ...bgItems];

  if (scrollItems.length && 'IntersectionObserver' in window) {
    let queued = false;
    const update = () => {
      queued = false;
      for (const it of scrollItems) {
        if (!it.visible) continue;
        const r = it.host.getBoundingClientRect();
        const p = (r.top + r.height / 2 - innerHeight / 2) / innerHeight;
        it.el.style.setProperty(it.prop, `${(p * it.travel).toFixed(1)}px`);
      }
    };
    const schedule = () => { if (!queued) { queued = true; requestAnimationFrame(update); } };
    const io = new IntersectionObserver((entries) => {
      for (const e of entries) {
        for (const it of scrollItems) {
          if (it.host === e.target) it.visible = e.isIntersecting;
        }
      }
      schedule();
    });
    const observed = new Set(scrollItems.map((it) => it.host));
    observed.forEach((host) => io.observe(host));
    addEventListener('scroll', schedule, { passive: true });
    addEventListener('resize', schedule);
  }

  // Fare tabanlı 2.5D derinlik: yalnız masaüstü ince işaretçide (dokunmatikte kapalı)
  if (!matchMedia('(pointer: fine)').matches) return;
  document.querySelectorAll('[data-depth-stage]').forEach((stage) => {
    const bg = stage.querySelector('[data-parallax-bg]');
    if (!bg) return;
    let raf = 0;
    let nx = 0;
    let ny = 0;
    const apply = () => {
      raf = 0;
      bg.style.setProperty('--dx', `${(-nx * 14).toFixed(1)}px`);
      bg.style.setProperty('--dy', `${(-ny * 10).toFixed(1)}px`);
    };
    stage.addEventListener('pointermove', (e) => {
      if (e.pointerType !== 'mouse') return;
      const r = stage.getBoundingClientRect();
      nx = ((e.clientX - r.left) / r.width - 0.5) * 2;
      ny = ((e.clientY - r.top) / r.height - 0.5) * 2;
      if (!raf) raf = requestAnimationFrame(apply);
    }, { passive: true });
    stage.addEventListener('pointerleave', () => {
      nx = 0;
      ny = 0;
      if (!raf) raf = requestAnimationFrame(apply);
    });
  });
}
