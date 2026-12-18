// Clique au centre de l'élément dont le nom commence par le texte donné, dans toutes les fenêtres. Usage : osascript -l JavaScript clic.js <application> <texte>
ObjC.import('CoreGraphics');
function run([app, text]) {
  const process = Application('System Events').processes.byName(app);
  const seen = [];
  const bulk = (elements, property) => { try { return elements[property](); } catch { return []; } };
  function find(parent) {
    const kids = parent.uiElements;
    const roles = bulk(kids, 'role'), names = [bulk(kids, 'title'), bulk(kids, 'description'), bulk(kids, 'value')];
    for (let i = 0; i < roles.length; i++) {
      const label = names.map(n => n[i]).find(n => typeof n === 'string' && n.length > 0);
      if (label) seen.push(roles[i] + ' ' + label);
      // Un texte simple n'est pas un bouton : titres et explications répètent les mêmes mots.
      if (label && label.startsWith(text) && roles[i] !== 'AXStaticText') return kids[i];
      const found = find(kids[i]);
      if (found) return found;
    }
  }
  for (let wait = 0; wait < 10; wait++, delay(1)) {
    for (const w of process.windows()) {
      const target = find(w);
      if (!target) continue;
      const [x, y] = target.position(), [width, height] = target.size();
      const at = { x: x + width / 2, y: y + height / 2 };
      for (const type of [$.kCGEventLeftMouseDown, $.kCGEventLeftMouseUp]) {
        $.CGEventPost($.kCGHIDEventTap, $.CGEventCreateMouseEvent(null, type, at, 0));
        delay(0.05);
      }
      delay(1.5);
      return `clic « ${text} » en ${at.x},${at.y}`;
    }
  }
  return `INTROUVABLE « ${text} » parmi :\n` + [...new Set(seen)].join('\n');
}
