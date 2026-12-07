const preview = document.querySelector('#preview');
const previewPhoto = window.molaPreviewPhoto || new URL('package/assets/coffee.jpg', location.href).href;

const sampleMenu = {
  businessName: 'Mola Coffee',
  logoPath: null,
  bannerPath: null,
  templateName: 'mola-coffee',
  categories: [
    { id: 1, name: 'Espresso Bar', items: [
      ['Espresso', 95, 'Yoğun ve dengeli çift shot.'],
      ['Flat White', 155, 'Çift espresso ve ince dokulu süt.'],
      ['Cappuccino', 145, 'Espresso, süt ve yoğun süt köpüğü.'],
      ['Filtre Kahve', 115, 'Günün çekirdeğiyle taze demlenir.'],
    ] },
    { id: 2, name: 'Soğuk Kahveler', items: [
      ['Iced Latte', 165, 'Espresso, soğuk süt ve buz.'],
      ['Cold Brew', 175, 'Soğuk demlenmiş, yumuşak içimli kahve.'],
      ['Espresso Tonic', 185, 'Tonik, çift espresso ve portakal kabuğu.'],
    ] },
    { id: 3, name: 'Kahve Yanına', items: [
      ['Tereyağlı Kruvasan', 135, 'İnce, çıtır katmanlar.'],
      ['Limonlu Kek', 145, 'Limon kabuğu ve ince limon sosu.'],
      ['Çikolatalı Kurabiye', 110, 'Bitter çikolata parçalı.'],
    ] },
  ].map(({ id, name, items }) => ({ id, name, sortOrder: id, products: items.map(
    ([name, price, description], index) => ({ id: id * 10 + index, name, price, description, imagePath: id === 1 && index === 1 ? previewPhoto : null, sortOrder: index })
  ) })),
};



preview.addEventListener('load', () => {
  const channel = new MessageChannel();
  channel.port1.onmessage = event => {
    if (event.data?.type === 'okutye:ready' && event.data.protocolVersion === 1) {
      channel.port1.postMessage({ type: 'okutye:menu', protocolVersion: 1, menu: sampleMenu });
    }
  };
  preview.contentWindow.postMessage({ type: 'okutye:init', protocolVersion: 1 }, '*', [channel.port2]);
});
preview.src = 'package/index.html';
