import type { ElementType, HTMLAttributes, ReactNode, Ref } from "react";
import { cx } from "../../lib/cx";

interface InspectorCardProps extends Omit<HTMLAttributes<HTMLDivElement>, "title"> {
  // The card's heading, printed in its header band.
  title: ReactNode;
  // What sits at the far edge of the header band: badges, a surfacing control, a
  // fold trigger. Absent on a card that only needs to say what it holds.
  headerTrailing?: ReactNode;
  // Whether the band responds to the pointer. A card whose band only names its
  // contents must not hover like a control, because nothing happens on a click.
  interactiveHeader?: boolean;
  // The element the body is rendered as. A plain card keeps the div; a foldout card
  // names the collapsible's content, because that is the element that carries the
  // `hidden` attribute when the card is closed.
  bodyAs?: ElementType;
  ref?: Ref<HTMLDivElement>;
  children: ReactNode;
}

// One card in the node inspector: a tinted header band closed by a hairline, with
// the card's contents in a body beneath it.
//
// Every group of inputs is one of these - a port, and the node's own fields - so
// the pane reads as a stack of the same object rather than a port list with loose
// fields underneath it. The elevation follows the pane: the body sits at bg-1 and
// the band one step up at bg-2, so a card's heading separates from its own body.
//
// The card owns the body element, not just its contents: the body's padding and
// background belong to the card's anatomy, and a caller that supplied its own
// wrapper would be one forgotten class away from contents flush against the card's
// edges. A foldout card names its body element through `bodyAs` instead.
//
// A foldout card wraps this in a Collapsible with `asChild`, which hands the card
// its `data-state`; that is why the rest props reach the root element.
export function InspectorCard({
  title,
  headerTrailing,
  interactiveHeader = false,
  bodyAs: Body = "div",
  ref,
  children,
  className,
  ...rest
}: InspectorCardProps) {
  return (
    <div ref={ref} className={cx("inspector-card", className)} {...rest}>
      <div
        className={cx(
          "inspector-card__head",
          interactiveHeader && "inspector-card__head--interactive",
        )}
      >
        <div className="inspector-card__title">{title}</div>
        {headerTrailing && <div className="inspector-card__trailing">{headerTrailing}</div>}
      </div>
      <Body className="inspector-card__body">{children}</Body>
    </div>
  );
}
