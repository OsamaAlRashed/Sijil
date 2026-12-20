# Quran data in quran.json.gz

- Uthmani text: The Noble Qur'an Encyclopedia (https://quranenc.com), packaged by the
  `quran-json` npm package (v3.1.2), licensed CC BY-SA 4.0.
- Tafsir: التفسير الميسر, King Fahd Glorious Qur'an Printing Complex, as packaged by the
  `@muslimjs/ar.muyassar` npm package (v1.0.0, MIT), which also provides page and juz numbers.

Format: { surahs: [{ n, name, count }], ayat: [[surah, ayah, page, juz, text, tafsir], ...] }

## Mushaf font
Page mode uses **KFGQPC Uthmanic Script HAFS** (`wwwroot/fonts/kfgqpc-uthmanic-hafs.otf`, version 0.09, unmodified),
© 2010 King Fahd Glorious Quran Printing Complex, Al-Madinah Al-Munawwarah. Its license (embedded in the font) grants use,
copying and distribution free of cost, on condition that the font is not sold or modified in any way.

## Recitation
Listening streams one mp3 per ayah from everyayah.com (`https://everyayah.com/data/<reciter>/SSSAAA.mp3`); nothing is bundled.
