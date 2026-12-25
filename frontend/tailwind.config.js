/** @type {import('tailwindcss').Config} */
module.exports = {
  presets: [require('@lifekit-hq/tokens/tailwind')],
  content: ['./src/**/*.{ts,html}', './node_modules/@lifekit-hq/ui/fesm2022/*.mjs'],
  theme: {
    extend: {
      // The Warm base's text face sets ~93 characters on a 65ch line at this size; the route scan's
      // line-length rule wants under 80, so assumption paragraphs cap at 56ch instead of `prose`.
      maxWidth: {measure: '56ch'},
    },
  },
};
