import { axe } from 'vitest-axe';

// Compared as a list of rule, help text and offending selectors, so a failure says what is wrong and where rather than
// dumping axe's result object. Colour contrast is off: jsdom does not lay anything out, so axe cannot measure it.
export async function axeViolations(container: Element) {
  const results = await axe(container, { rules: { 'color-contrast': { enabled: false } } });
  return results.violations.map((v) => ({
    rule: v.id,
    help: v.help,
    nodes: v.nodes.map((n) => n.target.join(' '))
  }));
}
