# Quran data in quran.json.gz

- Uthmani text: The Noble Qur'an Encyclopedia (https://quranenc.com), packaged by the
  `quran-json` npm package (v3.1.2), licensed CC BY-SA 4.0.
- Tafsir: التفسير الميسر, King Fahd Glorious Qur'an Printing Complex, as packaged by the
  `@muslimjs/ar.muyassar` npm package (v1.0.0, MIT), which also provides page and juz numbers.

Format: { surahs: [{ n, name, count }], ayat: [[surah, ayah, page, juz, text, tafsir], ...] }

## Mushaf font
Page mode uses **Amiri Quran** (`wwwroot/fonts/amiri-quran-400.woff2`, Arabic subset from `@fontsource/amiri-quran` 5.3.1),
© The Amiri Project Authors, SIL Open Font License 1.1 (same license file as Amiri: `wwwroot/fonts/OFL-Amiri.txt`).
