// Fotos de EJEMPLO para la demo: una fachada de tienda dibujada con canvas (no hay fotos reales de ningún local).
// Se usan en las marcaciones sembradas y en el botón «Usar foto de ejemplo» de la pantalla de marcar, para que se pueda
// probar el flujo completo desde un computador sin cámara.

const TOLDOS = [
  ['#d94b4b', '#fff3e6'],
  ['#2f7d5b', '#f1fbe9'],
  ['#2d5fa8', '#eef4ff'],
  ['#c27a1a', '#fff8e8'],
];

export async function fotoDeEjemplo(nombreLocal: string): Promise<Blob> {
  const W = 640, H = 480;
  const c = document.createElement('canvas');
  c.width = W;
  c.height = H;
  const g = c.getContext('2d')!;
  let semilla = [...nombreLocal].reduce((a, ch) => (a * 31 + ch.charCodeAt(0)) >>> 0, 7);
  const azar = () => ((semilla = (semilla * 1664525 + 1013904223) >>> 0) / 2 ** 32);
  const [toldo, claro] = TOLDOS[semilla % TOLDOS.length];

  // cielo y vereda
  const cielo = g.createLinearGradient(0, 0, 0, H * 0.6);
  cielo.addColorStop(0, '#9fd3f5');
  cielo.addColorStop(1, '#e6f4fb');
  g.fillStyle = cielo;
  g.fillRect(0, 0, W, H);
  g.fillStyle = '#b9b2a6';
  g.fillRect(0, H * 0.82, W, H * 0.18);
  g.fillStyle = '#a39b8e';
  for (let x = 0; x < W; x += 64) g.fillRect(x, H * 0.82, 2, H * 0.18);

  // fachada
  g.fillStyle = '#efe6d6';
  g.fillRect(70, 90, W - 140, H * 0.82 - 90);
  g.fillStyle = '#d8ccb6';
  g.fillRect(70, 90, W - 140, 14);

  // letrero
  g.fillStyle = '#2e2a26';
  g.fillRect(110, 112, W - 220, 58);
  g.fillStyle = '#fff6df';
  g.font = 'bold 30px system-ui, sans-serif';
  g.textAlign = 'center';
  g.textBaseline = 'middle';
  g.fillText(nombreLocal.toUpperCase().slice(0, 26), W / 2, 142, W - 240);

  // toldo a rayas
  const yT = 182, hT = 46;
  for (let i = 0, x = 90; x < W - 90; i++, x += 40) {
    g.fillStyle = i % 2 ? claro : toldo;
    g.beginPath();
    g.moveTo(x, yT);
    g.lineTo(x + 40, yT);
    g.lineTo(x + 46, yT + hT);
    g.lineTo(x + 6, yT + hT);
    g.closePath();
    g.fill();
  }

  // vitrina con productos y puerta
  g.fillStyle = '#5b7f93';
  g.fillRect(110, 245, 270, 140);
  g.fillStyle = '#3e5a69';
  g.fillRect(420, 245, 110, 148);
  g.fillStyle = '#d9c38a';
  g.fillRect(505, 315, 8, 8);
  for (let fila = 0; fila < 3; fila++) {
    g.fillStyle = '#8a6a4a';
    g.fillRect(118, 285 + fila * 40, 254, 4);
    for (let x = 124; x < 360; x += 18 + azar() * 10) {
      const h = 16 + azar() * 16;
      g.fillStyle = `hsl(${Math.floor(azar() * 360)}, 60%, 55%)`;
      g.fillRect(x, 285 + fila * 40 - h, 12, h);
    }
  }
  g.fillStyle = 'rgba(255,255,255,.18)';
  g.beginPath();
  g.moveTo(130, 245);
  g.lineTo(200, 245);
  g.lineTo(140, 385);
  g.lineTo(110, 385);
  g.closePath();
  g.fill();

  // marca de agua: que nadie la confunda con una foto real
  g.fillStyle = 'rgba(0,0,0,.55)';
  g.fillRect(0, H - 34, W, 34);
  g.fillStyle = '#fff';
  g.font = '600 16px system-ui, sans-serif';
  g.textAlign = 'left';
  g.fillText('Foto de ejemplo · Demo de Mercaderismo', 14, H - 17);
  g.textAlign = 'right';
  g.fillText(new Date().toLocaleString('es-EC', { timeZone: 'America/Guayaquil', hour12: false }), W - 14, H - 17);

  return new Promise((ok, mal) => c.toBlob((b) => (b ? ok(b) : mal(new Error('canvas'))), 'image/jpeg', 0.82));
}
