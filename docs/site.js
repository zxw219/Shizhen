'use strict';

const split = document.querySelector('.split');
const range = split.querySelector('input');
function showComparison() {
  split.style.setProperty('--cut', range.value + '%');
  range.setAttribute('aria-valuetext', range.value + '%');
}
range.addEventListener('input', showComparison);
range.disabled = false;
showComparison();

const dialog = document.querySelector('dialog');
const video = dialog.querySelector('video');
const watch = document.querySelector('#watch');
if (typeof dialog.showModal === 'function') {
  watch.setAttribute('aria-haspopup', 'dialog');
  watch.addEventListener('click', event => {
    if (event.ctrlKey || event.shiftKey || event.metaKey || event.altKey) return;
    event.preventDefault();
    dialog.showModal();
    video.play().catch(() => {
      // If autoplay is blocked, the native controls and MP4 link remain available.
      if (dialog.open) video.focus();
    });
  });
  dialog.querySelector('button').addEventListener('click', () => dialog.close());
  dialog.addEventListener('close', () => {
    video.pause();
    video.currentTime = 0;
  });
}
