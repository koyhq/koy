import { ribbon } from './ribbon.js?v=035';

const clamp = x => Math.min(1, Math.max(0, x));
const ease = x => x * x * (3 - 2 * x);

export function initJourney() {
  const root = document.querySelector('[data-journey]');
  if (!root) return;
  const desk = root.querySelector('[data-desktop]');
  const notch = desk.querySelector('button');
  const album = desk.querySelector('#album');
  const compact = desk.querySelector('.desktop__small');
  const dock = desk.querySelector('.desktop__dock');
  const dot = desk.querySelector('.desktop__dot');
  const hint = root.querySelector('.scroll-link');
  const draw = ribbon(root.querySelector('canvas'));
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  let previous = -1, frame = 0, resized = true, override;
  let startX, startY, endX, endY, width, height, manualAt;
  root.classList.add('has-journey');

  function paint() {
    frame = 0;
    const bounds = root.getBoundingClientRect();
    const pin = root.firstElementChild;
    const range = bounds.height - pin.offsetHeight;
    const p = reduced.matches ? 0 : clamp(-bounds.top / (range > 1 ? range : pin.offsetHeight * .65));
    if (p === previous && !resized) return;
    if (resized) {
      // Konumlar v0.3.5'in 2x ekran görüntüsündeki beyaz nokta ve ilk Dock simgesidir.
      width = desk.clientWidth;
      height = desk.clientHeight;
      startX = notch.offsetLeft + notch.offsetWidth * .442;
      startY = notch.offsetWidth * 704 / 1224 * .635;
      endX = dock.offsetLeft + dock.offsetWidth * .052;
      endY = dock.offsetTop + dock.offsetHeight * .455;
    }
    if (override !== undefined && Math.abs(p - manualAt) >= .32) {
      override = undefined;
      notch.classList.remove('manual');
    }
    draw(p, resized);
    resized = false;
    previous = p;
    const travel = ease(clamp((p - .09) / .80));
    const autoFold = ease(clamp((p - .13) / .48));
    // Elle seçilen durumdan kaydırma konumuna kesintisiz dön.
    const mix = override === undefined ? 1 : ease(clamp((Math.abs(p - manualAt) - .04) / .28));
    const fold = (1 - mix) * Number(!override) + mix * autoFold;
    const shown = fold < .65;
    if (notch.getAttribute('aria-expanded') !== String(shown)) notch.setAttribute('aria-expanded', String(shown));
    album.style.transform = 'scale(' + (1 - .55*fold) + ',' + (1 - .9*fold) + ')';
    album.style.opacity = clamp(1 - fold*1.6);
    compact.style.opacity = clamp((fold - .45) * 4);
    desk.style.transform = 'scale(' + (1 + .055 * ease(p)) + ')';
    const arc = Math.sin(Math.PI * travel);
    const x = startX + (endX - startX) * travel + arc * width * .12;
    const y = startY + (endY - startY) * travel + arc * height * .13;
    dot.style.transform = 'translate(' + x + 'px,' + y + 'px)';
    dot.style.opacity = override === undefined ? Math.min(1, travel * 20, (1-travel) * 15) : 0;
    dock.style.transformOrigin = '5.2% 45.5%';
    dock.style.transform = 'scale(' + (1 + .09 * ease(clamp((p-.55)/.34))) + ')';
    hint.style.opacity = 1 - .7 * ease(p);
  }

  function schedule() {
    if (!frame) frame = requestAnimationFrame(paint);
  }
  function reset() {
    resized = true;
    schedule();
  }
  function setOpen(open) {
    override = open;
    manualAt = previous;
    notch.classList.add('manual');
    previous = -1;
    schedule();
  }
  notch.addEventListener('click', () => setOpen(notch.getAttribute('aria-expanded') !== 'true'));
  notch.addEventListener('keydown', e => {
    if (e.key === 'Escape') setOpen(false);
  });
  function scroll() {
    if (reduced.matches) return;
    schedule();
  }
  window.addEventListener('scroll', scroll, { passive: true });
  window.addEventListener('resize', reset);
  reduced.addEventListener('change', reset);
  if ('ResizeObserver' in window) new ResizeObserver(reset).observe(desk);
  paint();
}
