import { forwardRef, type HTMLAttributes } from "react";
import { cx } from "../../lib/cx";

// The shared chip shell: a bordered, rounded box, used two ways. Statically,
// with a chip-header row inside (an icon and a label) for read-only labels like
// a file name. Collapsibly, as the root of CollapsibleChip, where the header is
// a trigger and a content panel expands below it.
//
// Not interactive on its own: a static chip is a label, not a button. Any
// hover affordance comes from the header inside it, and only when the header is
// a button.
export const Chip = forwardRef<HTMLSpanElement, HTMLAttributes<HTMLSpanElement>>(
  function Chip({ className, children, ...rest }, ref) {
    return (
      <span ref={ref} className={cx("chip", className)} {...rest}>
        {children}
      </span>
    );
  },
);
