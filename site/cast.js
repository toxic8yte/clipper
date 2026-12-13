const cast = [
 ['default','Скрепыш','Похоже, ты собираешься меня скачать!'],
 ['skater','Скейтер','Ещё одна попытка. В этот раз точно приземлюсь!'],
 ['goth','Готичка','Тёмная тема — моё самое светлое решение.'],
 ['metalcore','Металкорщик','На счёт три открываем FL Studio!'],
 ['gopnique','Гопник','Слышь, а семечки в архиве есть?'],
 ['elf','Эльф-автомеханик','Подкрутил пару рун. Заводи!'],
 ['moon','Луна','Ещё одну главу. И ещё чашечку.'],
 ['gold','Злата','Я бы добавила немного золота. Вот сюда.'],
 ['punk','Панк','У меня репетиция. Зажмёшь Ctrl?'],
 ['rose','Роза','А если покрасить пятницу в розовый?'],
 ['matcha','Матча','Твой плейлист. Мой чай. Идеально.'],
 ['orbitarchik','Орбитарчик','Руки вверх. Я уже.']
];
const el = id => document.getElementById(id);
let current = 0;
function select(i) {
  current = i;
  const [id,name,line] = cast[i];
  el('portrait').src = 'img/'+id+'.png';
  el('portrait').alt = el('name').textContent = name;
  el('line').textContent = line;
  el('count').textContent = String(i+1).padStart(2,'0')+' / '+cast.length;
  Array.from(el('choices').children).forEach((b,j)=>b.setAttribute('aria-pressed',j===i));
}
cast.forEach(([id,name],i)=>{
  const button = document.createElement('button');
  const img = new Image();
  img.src='img/'+id+'.png';
  img.alt=button.title=name;
  button.append(img);
  button.onclick=()=>select(i);
  el('choices').append(button);
});
el('actor').onclick=()=>select((current+1)%cast.length);
select(0);
