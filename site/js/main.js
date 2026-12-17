import { initJourney } from './journey.js?v=035';
// Alt modüller sürüm etiketiyle yüklenir: güncellemede eski önbellek karışmasın (docs/MAP.md).
import { initReveal } from './reveal.js?v=20261112-2';
import { initTabs } from './tabs.js?v=035';
import { initVersion } from './version.js?v=035';
import { initCopy } from './copy.js?v=20261112-2';
import { initNotch } from './notch.js?v=20261209';
import { initParallax } from './parallax.js?v=20261209';

initJourney();
initReveal();
document.documentElement.classList.add('js');
document.querySelectorAll('[data-tabs]').forEach(initTabs);
initCopy();
document.querySelectorAll('[data-notch]').forEach(initNotch);
initParallax();
initVersion();
