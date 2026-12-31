// Run with node --test tests/site.mjs. No browser, network or npm install.
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { runInNewContext } from 'node:vm';

const docs = new URL('../docs/', import.meta.url);
const read = file => readFileSync(new URL(file, docs), 'utf8');
const repo = 'https://github.com/zxw219/Shizhen';
const version = read('../app.manifest').match(/assemblyIdentity version="(\d+\.\d+\.\d+)\./)[1];

for (const file of ['index.html', 'en.html']) {
  test(file + ' points to the correct build and serves its assets locally', () => {
    const html = read(file);
    const app = JSON.parse(html.match(/<script type="application\/ld\+json">([\s\S]*?)<\/script>/)[1]);
    const download = repo + '/releases/download/v' + version + '/Shizhen-' + version + '-windows-x64.zip';
    assert.equal(app.softwareVersion, version);
    assert.equal(app.downloadUrl, download);
    assert.ok(html.includes('class="download" href="' + download + '"'));
    assert.ok(html.includes('class="star" href="' + repo + '"'));
    assert.ok(html.includes('rel="canonical" href="' + app.url + '"'));
    assert.ok(read('sitemap.xml').includes('<loc>' + app.url + '</loc>'));
    for (const [, src] of html.matchAll(/\bsrc="([^"]+)"/g)) {
      const url = new URL(src, docs);
      assert.ok(url.href.startsWith(docs.href) && existsSync(url), src);
    }
    assert.ok(html.includes('href="recorder-demo.mp4"'));
    for (const id of ['annotate', 'compare', 'record']) {
      assert.ok(html.includes('id="' + id + '"') && html.includes('for="' + id + '"'));
      assert.ok(read('site.css').includes('#' + id + ':checked ~ .stage'));
    }
  });
}

test('comparison range, video playback, close and plain link fallback', () => {
  const range = { value: '50', disabled: true, setAttribute() {}, addEventListener(_, fn) { this.update = fn; } };
  const split = { querySelector: () => range, style: { setProperty(name, value) { this[name] = value; } } };
  const video = { currentTime: 4, play: async () => { video.running = true; }, pause: () => { video.running = false; } };
  const button = { addEventListener(_, fn) { this.click = fn; } };
  const dialog = {
    querySelector: tag => tag === 'video' ? video : button,
    addEventListener(_, fn) { this.onclose = fn; },
    showModal() { this.open = true; },
    close() { this.open = false; this.onclose(); }
  };
  const watch = { setAttribute() {}, addEventListener(_, fn) { this.click = fn; } };
  const document = { querySelector: key => ({ '.split': split, dialog, '#watch': watch })[key] };
  runInNewContext(read('site.js'), { document });
  assert.equal(range.disabled, false);
  assert.equal(split.style['--cut'], '50%');
  for (const value of ['0', '63', '100']) {
    range.value = value;
    range.update();
    assert.equal(split.style['--cut'], value + '%');
  }
  watch.click({ ctrlKey: true });
  assert.ok(!dialog.open);
  watch.click({ preventDefault() {} });
  assert.ok(dialog.open && video.running);
  button.click();
  assert.ok(!dialog.open && !video.running);
  assert.equal(video.currentTime, 0);
  delete dialog.showModal;
  delete watch.click;
  runInNewContext(read('site.js'), { document });
  assert.equal(watch.click, undefined);
});
