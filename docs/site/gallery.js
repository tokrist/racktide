(() => {
  'use strict';

  const viewer = document.querySelector('.image-viewer');
  if (!viewer || typeof viewer.showModal !== 'function') return;

  // Only documentation screenshots belong to the gallery, never the brand icon.
  const images = [...document.querySelectorAll('main img')].filter(image =>
    new URL(image.src).pathname.includes('/assets/screenshots/'));
  if (!images.length) return;

  const picture = viewer.querySelector('.viewer-picture');
  const image = picture.querySelector('img');
  const error = viewer.querySelector('.viewer-error');
  const caption = viewer.querySelector('.viewer-caption');
  const count = viewer.querySelector('.viewer-count');
  const previous = viewer.querySelector('.viewer-previous');
  const next = viewer.querySelector('.viewer-next');
  const close = viewer.querySelector('.viewer-close');
  let current = 0;
  let opener;

  function show(index) {
    current = (index + images.length) % images.length;
    const source = images[current];
    error.hidden = true;
    image.hidden = false;
    picture.setAttribute('aria-busy', 'true');
    image.alt = source.alt;
    image.src = source.src;
    caption.textContent = source.alt;
    count.textContent = `${current + 1} / ${images.length}`;
    previous.disabled = next.disabled = images.length === 1;
  }

  image.addEventListener('load', () => picture.setAttribute('aria-busy', 'false'));
  image.addEventListener('error', () => {
    picture.setAttribute('aria-busy', 'false');
    image.hidden = true;
    error.hidden = false;
  });

  images.forEach((source, index) => {
    let link = source.closest('a');
    if (!link) {
      link = document.createElement('a');
      source.before(link);
      link.append(source);
    }
    link.href = source.src;
    link.classList.add('screenshot-link');
    link.setAttribute('aria-label', `View ${source.alt || 'screenshot'}`);
    link.setAttribute('aria-haspopup', 'dialog');
    link.addEventListener('click', event => {
      // Retain normal browser actions such as Ctrl+click to open the original.
      if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button) return;
      event.preventDefault();
      opener = link;
      show(index);
      viewer.showModal();
      document.documentElement.classList.add('viewer-open');
      close.focus();
    });
  });

  previous.addEventListener('click', () => show(current - 1));
  next.addEventListener('click', () => show(current + 1));
  close.addEventListener('click', () => viewer.close());
  viewer.addEventListener('keydown', event => {
    if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
      event.preventDefault();
      show(current + (event.key === 'ArrowLeft' ? -1 : 1));
    }
  });
  viewer.addEventListener('click', event => {
    if (event.target === viewer) viewer.close();
  });
  viewer.addEventListener('close', () => {
    document.documentElement.classList.remove('viewer-open');
    opener?.focus({ preventScroll: true });
  });
})();
