/** @type {import('tailwindcss').Config} */
module.exports = {
  content: [
    './apps/wsm/src/**/*.{ts,tsx,html}',
    './libs/module-injection/src/**/*.{ts,tsx}',
    './apps/payment_fix/src/**/*.{ts,tsx}',
  ],
  theme: {
    extend: {},
  },
  plugins: [require('@tailwindcss/forms')],
};
