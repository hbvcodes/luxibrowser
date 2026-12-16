'use strict';

// The Speed Dial calls this on each keystroke. Only parse local, bounded input.
globalThis.quickAnswer = (() => {
  const units = new Map();
  function unit(kind, symbol, scale, aliases, zero = 0) {
    const definition = { kind, symbol, scale, zero };
    for (const name of [symbol.toLowerCase(), ...aliases.split('|')]) units.set(name, definition);
  }

  // Each family has one base unit. Temperature also has an offset.
  unit('length', 'mm', .001, 'millimeter|millimeters');
  unit('length', 'cm', .01, 'centimeter|centimeters');
  unit('length', 'm', 1, 'meter|meters');
  unit('length', 'km', 1000, 'kilometer|kilometers');
  unit('length', 'in', .0254, 'inch|inches');
  unit('length', 'ft', .3048, 'foot|feet');
  unit('length', 'yd', .9144, 'yard|yards');
  unit('length', 'mi', 1609.344, 'mile|miles');
  unit('length', 'nmi', 1852, 'nautical mile|nautical miles');

  unit('speed', 'm/s', 1, 'mps|meters per second|meter per second|m per s');
  unit('speed', 'ft/s', .3048, 'fps|feet per second|foot per second');
  unit('speed', 'km/h', 1 / 3.6, 'kmh|kph|km/hr|km per hour|km per h|kilometers per hour|kilometer per hour');
  unit('speed', 'mph', 1609.344 / 3600, 'mi/h|miles per hour|mile per hour');
  unit('speed', 'kn', 1852 / 3600, 'kt|kts|knot|knots');

  unit('temperature', '°C', 1, 'c|celsius');
  unit('temperature', '°F', 5 / 9, 'f|fahrenheit', 32);
  unit('temperature', 'K', 1, 'kelvin', 273.15);

  unit('mass', 'mg', .000001, 'milligram|milligrams');
  unit('mass', 'g', .001, 'gram|grams');
  unit('mass', 'kg', 1, 'kilogram|kilograms|kilo|kilos');
  unit('mass', 't', 1000, 'tonne|tonnes|metric ton|metric tons');
  unit('mass', 'oz', .45359237 / 16, 'ounce|ounces');
  unit('mass', 'lb', .45359237, 'lbs|pound|pounds');
  unit('mass', 'st', .45359237 * 14, 'stone|stones');

  unit('time', 'ms', .001, 'millisecond|milliseconds');
  unit('time', 's', 1, 'sec|secs|second|seconds');
  unit('time', 'min', 60, 'mins|minute|minutes');
  unit('time', 'h', 3600, 'hr|hrs|hour|hours');
  unit('time', 'd', 86400, 'day|days');
  unit('time', 'wk', 604800, 'week|weeks');

  function lookup(name) {
    return units.get(name.replace(/metre/g, 'meter').replace(/^(?:degrees? |° )(?=[cf])/, ''));
  }

  function inRange(value) {
    return Math.abs(value) <= Number.MAX_SAFE_INTEGER;
  }

  function format(value, digits) {
    if (!inRange(value)) return null;
    return String(Number.isInteger(value) ? value : Number(value.toPrecision(digits)));
  }

  function convert(amount, from, to) {
    const source = lookup(from);
    const target = lookup(to);
    if (!source || !target || source.kind !== target.kind || !inRange(amount)) return null;
    const base = (amount - source.zero) * source.scale;
    const result = format(base / target.scale + target.zero, 10);
    return result === null ? null : result + ' ' + target.symbol;
  }

  const precedence = { '+': 1, '-': 1, '*': 2, '/': 2, '^': 3 };
  function calculate(input) {
    const text = input.replace(/×| x /g, '*').replace(/÷/g, '/').replace(/\*\*/g, '^')
      .replace(/% *of /g, '/100*');
    const tokens = text.match(/(?:\d+\.?\d*|\.\d+)(?:e[+-]?\d+)?|[-+*/^()]/g);
    if (!tokens || tokens.join('') !== text.replaceAll(' ', '')) return null;
    let index = 0;
    let operated = false;
    // Consume higher precedence terms first. Exponentiation groups right to left.
    function expression(minimum) {
      const token = tokens[index++];
      let value;
      if (token === '(') {
        value = expression(1);
        if (tokens[index++] !== ')') return NaN;
      } else if (token === '-' || token === '+') {
        value = (token === '-' ? -1 : 1) * expression(3);
      } else {
        value = Number(token);
      }
      while (precedence[tokens[index]] >= minimum) {
        const op = tokens[index++];
        const right = expression(precedence[op] + (op === '^' ? 0 : 1));
        if (!inRange(value) || !inRange(right)) return NaN;
        operated = true;
        switch (op) {
          case '+': case '-': {
            const sum = op === '+' ? value + right : value - right;
            // Avoid tiny residues when cancelling decimals such as 0.1 + 0.2 - 0.3.
            value = !Number.isInteger(sum) && Math.abs(sum) <= Math.abs(value) * Number.EPSILON ? 0 : sum;
            break;
          }
          case '*': value *= right; break;
          case '/': value /= right; break;
          case '^': value **= right; break;
        }
      }
      return value;
    }
    const result = expression(1);
    return operated && index === tokens.length ? format(result, 12) : null;
  }

  return function quickAnswer(query) {
    if (typeof query !== 'string' || query.length > 160) return null;
    const text = query.trim().toLowerCase().replace(/\s+/g, ' ').replace(/−/g, '-').replace(/ ?=$/, '');
    const conversion = /^([+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?) *([a-z°/ ]+?) (?:to|in) ([a-z°/ ]+)$/.exec(text);
    return conversion ? convert(Number(conversion[1]), conversion[2], conversion[3]) : calculate(text);
  };
})();
