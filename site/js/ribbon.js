// Tek bir çizgi demeti. Yalnızca kaydırma ve boyut değişimlerinde yeniden çizilir.
export function ribbon(canvas) {
  const ctx = canvas.getContext('2d');
  if (!ctx) return () => {};
  let w, h, ink;
  return (progress, resize) => {
    if (resize || !w) {
      w = canvas.clientWidth;
      h = canvas.clientHeight;
      const ratio = Math.min(devicePixelRatio || 1, 1.6);
      canvas.width = Math.round(w * ratio);
      canvas.height = Math.round(h * ratio);
      ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
      ink = ctx.createLinearGradient(0, 0, w, 0);
      ink.addColorStop(0, '#69ddff');
      ink.addColorStop(.38, '#4285ff');
      ink.addColorStop(.65, '#a6ccff');
      ink.addColorStop(1, '#c9a8ff');
    }
    ctx.clearRect(0, 0, w, h);
    ctx.strokeStyle = ink;
    ctx.lineWidth = .85;
    const narrow = w <= 960;
    const bend = Math.sin(progress * Math.PI);
    for (let j = 0; j < 32; j++) {
      const z = j / 31;
      ctx.globalAlpha = .09 + .37 * Math.pow(z, 2);
      ctx.beginPath();
      if (narrow) {
        ctx.moveTo(-.04*w, (.84 + z*.13 - .12*progress)*h);
        ctx.bezierCurveTo(.32*w, (1.22-.25*z)*h, .51*w, (.63+.21*z-.19*bend)*h, .74*w, .71*h);
        ctx.bezierCurveTo(.87*w, (.69-.21*z)*h, .94*w, (.55+.12*z-.14*bend)*h, 1.1*w, (.61+.18*z)*h);
      } else {
        ctx.moveTo(-.04*w, (.81 + z*.15 - .04*progress)*h);
        ctx.bezierCurveTo(.18*w, (1.16-.29*z)*h, .39*w, (.76+.14*z-.12*bend)*h,
          .6*w, (.73 - z*.13 - .18*progress)*h);
        ctx.bezierCurveTo(.78*w, (.67-.37*z-.55*progress)*h, .84*w, (.06+.22*z+.3*bend)*h,
          1.08*w, (.21+.25*z+.27*progress)*h);
      }
      ctx.stroke();
    }
  };
}
