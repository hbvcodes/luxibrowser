'use strict';

// Run with node --test tools/quick-answer.test.cjs
const test = require('node:test');
const assert = require('node:assert/strict');
require('../Assets/Chrome/quick-answer.js');
const { quickAnswer } = globalThis;

test('arithmetic respects precedence and unary signs', () => {
  const examples = [
    ['2 + 3 * 4', '14'], ['(7 + 3) × 4', '40'], ['.5 + .25 =', '0.75'],
    ['2^3^2', '512'], ['-2 ** 2', '-4'], ['2^-3', '0.125'], ['(-2)^2', '4'],
    ['−(1 - 3) ÷ 4', '0.5'], ['20% of 80', '16'], ['0.1 + 0.2 - 0.3', '0'],
    ['1e2 + 5', '105'], ['1/3', '0.333333333333']
  ];
  for (const [input, expected] of examples) assert.equal(quickAnswer(input), expected, input);
});

test('unit conversions accept abbreviations, UK spellings and temperature offsets', () => {
  const examples = [
    ['10 mi to km', '16.09344 km'], ['1 metre in cm', '100 cm'], ['12 in to feet', '1 ft'],
    ['36 km/h in m/s', '10 m/s'], ['60 mph to kilometres per hour', '96.56064 km/h'],
    ['  0°C   to   °F  ', '32 °F'], ['-40 F to celsius', '-40 °C'], ['273.15 K to C', '0 °C'],
    ['72 degrees Fahrenheit in C', '22.22222222 °C'], ['1 kg to lbs', '2.204622622 lb'],
    ['1 stone in pounds', '14 lb'], ['1.5 hours in minutes', '90 min'], ['2 days to seconds', '172800 s']
  ];
  for (const [input, expected] of examples) assert.equal(quickAnswer(input), expected, input);
});

test('partial, unrelated, unsafe and oversized inputs return null', () => {
  for (const input of [
    undefined, null, 1, '', '42', '-80', '1e2', '1 2 + 3', '2 +', '(1+2', '2+2)', '1..2+3',
    '100 kg in metres', '1 ml to kg', '5 kg to', '10 mins ago', 'https://example.org/2+3',
    'Math.sqrt(4)', 'x=1+2', '<button>2+2</button>', '0/0', '1/0', '(1/0)^0', '(-1)^.5',
    '9007199254740993 - 9007199254740992', '2^999999999', '2'.repeat(158) + '+12',
    '('.repeat(160), '1+'.repeat(80)
  ]) assert.equal(quickAnswer(input), null, String(input));
});
