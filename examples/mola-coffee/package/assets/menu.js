const brand = document.querySelector('#brand');
const footerBrand = document.querySelector('#footer-brand');
const mark = document.querySelector('.mark');
const logo = document.createElement('img');
logo.alt = '';
const cover = document.querySelector('#cover');
const defaultCover = cover.getAttribute('src');
const form = document.querySelector('#search-form');
const search = document.querySelector('#search');
const filters = document.querySelector('#categories');
const results = document.querySelector('#results');
const announcement = document.querySelector('#announcement');
const money = new Intl.NumberFormat('tr-TR', { style: 'currency', currency: 'TRY' });
let categories = [];
let active = null;

function node(tag, text, className) {
  const element = document.createElement(tag);
  element.textContent = text;
  if (className) element.className = className;
  return element;
}

function validMenu(menu) {
  return typeof menu?.businessName === 'string' && Array.isArray(menu.categories) &&
    menu.categories.every(category => Number.isSafeInteger(category?.id) &&
      typeof category.name === 'string' && Number.isFinite(category.sortOrder) &&
      Array.isArray(category.products) && category.products.every(product =>
        Number.isSafeInteger(product?.id) && typeof product.name === 'string' &&
        Number.isFinite(product.price) && Number.isFinite(product.sortOrder) &&
        (product.description === null || typeof product.description === 'string')));
}

function imageUrl(value) {
  if (typeof value !== 'string' || !value) return null;
  try {
    const url = new URL(value, location.href);
    return ['https:', 'http:'].includes(url.protocol) ? url.href : null;
  } catch { return null; }
}

function showCover() {
  cover.alt = 'Kobalt mavi zeminde latte fincanı';
  if (cover.getAttribute('src') !== defaultCover) cover.src = defaultCover;
}

cover.addEventListener('error', showCover);
logo.addEventListener('error', () => { logo.remove(); mark.hidden = false; });
logo.addEventListener('load', () => { mark.before(logo); mark.hidden = true; });

function renderFilters() {
  filters.replaceChildren();
  const options = [{ id: null, name: 'Tümü' }, ...categories];
  for (const category of options) {
    const button = node('button', category.name, 'category');
    button.type = 'button';
    button.setAttribute('aria-pressed', String(category.id === active));
    button.addEventListener('click', () => {
      active = category.id;
      for (const option of filters.children) option.setAttribute('aria-pressed', String(option === button));
      renderResults();
    });
    filters.append(button);
  }
}

function renderResults() {
  const query = search.value.trim().toLocaleLowerCase('tr-TR');
  const groups = document.createDocumentFragment();
  let count = 0;
  for (const category of categories) {
    if (active !== null && category.id !== active) continue;
    const matches = category.products.filter(product =>
      `${product.name} ${product.description ?? ''}`.toLocaleLowerCase('tr-TR').includes(query));
    if (!matches.length) continue;
    count += matches.length;
    const section = document.createElement('section');
    const heading = node('h3', category.name);
    heading.id = `category-${category.id}`;
    section.className = 'group';
    section.setAttribute('aria-labelledby', heading.id);
    const list = node('ul', '', 'products');
    for (const product of matches) {
      const item = node('li', '', 'product');
      const copy = node('div', '', 'product-copy');
      copy.append(node('h4', product.name), node('span', money.format(product.price), 'price'));
      if (product.description) copy.append(node('p', product.description));
      const photoUrl = imageUrl(product.imagePath);
      if (photoUrl) {
        const photo = document.createElement('img');
        photo.className = 'product-photo';
        photo.alt = '';
        photo.width = 72;
        photo.height = 72;
        photo.loading = 'lazy';
        photo.addEventListener('error', () => photo.remove(), { once: true });
        photo.src = photoUrl;
        item.append(photo);
      }
      item.append(copy);
      list.append(item);
    }
    section.append(heading, list);
    groups.append(section);
  }
  results.replaceChildren(groups);
  announcement.textContent = `${count} ürün gösteriliyor.`;
  if (count) return;
  if (!categories.length) {
    results.append(node('p', 'Menü henüz eklenmedi.', 'message'));
    return;
  }
  const empty = document.createElement('div');
  const clear = node('button', 'Tüm ürünleri göster', 'clear');
  clear.type = 'button';
  clear.addEventListener('click', () => {
    active = null;
    search.value = '';
    renderFilters();
    renderResults();
    search.focus();
  });
  empty.append(node('p', 'Aramana uygun ürün bulunamadı.', 'message'), clear);
  results.append(empty);
}

function updateMenu(menu) {
  if (!validMenu(menu)) {
    form.hidden = true;
    filters.hidden = true;
    announcement.textContent = '';
    const error = node('p', 'Menü bilgileri okunamadı.', 'message');
    error.setAttribute('role', 'alert');
    results.replaceChildren(error);
    return;
  }
  const name = menu.businessName.trim() || 'Mola Coffee';
  brand.textContent = name;
  footerBrand.textContent = name;
  document.title = `${name} · Menü`;
  const logoUrl = imageUrl(menu.logoPath);
  if (logoUrl) {
    if (logo.getAttribute('src') !== logoUrl) logo.src = logoUrl;
  } else {
    logo.removeAttribute('src');
    logo.remove();
    mark.hidden = false;
  }
  const coverUrl = imageUrl(menu.bannerPath);
  if (coverUrl) {
    cover.alt = '';
    if (cover.getAttribute('src') !== coverUrl) cover.src = coverUrl;
  } else showCover();

  const byOrder = (first, second) => first.sortOrder - second.sortOrder || first.id - second.id;
  categories = menu.categories.filter(category => category.products.length > 0).sort(byOrder)
    .map(category => ({ ...category, products: [...category.products].sort(byOrder) }));
  if (!categories.some(category => category.id === active)) active = null;
  form.hidden = !categories.length;
  filters.hidden = !categories.length;
  const focused = [...filters.children].indexOf(document.activeElement);
  renderFilters();
  if (focused >= 0 && !filters.hidden) filters.children[Math.min(focused, filters.children.length - 1)].focus();
  renderResults();
}

form.addEventListener('submit', event => event.preventDefault());
search.addEventListener('input', renderResults);

function connect(event) {
  if (window.parent === window || event.source !== window.parent || event.ports.length !== 1 ||
      event.data?.type !== 'okutye:init' || event.data.protocolVersion !== 1) return;
  window.removeEventListener('message', connect);
  const [port] = event.ports;
  port.onmessage = event => {
    if (event.data?.type === 'okutye:menu' && event.data.protocolVersion === 1) updateMenu(event.data.menu);
  };
  port.postMessage({ type: 'okutye:ready', protocolVersion: 1 });
  window.addEventListener('pagehide', () => port.close(), { once: true });
}

window.addEventListener('message', connect);
