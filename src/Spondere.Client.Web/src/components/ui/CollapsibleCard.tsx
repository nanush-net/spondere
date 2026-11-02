import type { ElementType, HTMLAttributes, KeyboardEvent, ReactNode, Ref } from "react";
import * as Collapsible from "@radix-ui/react-collapsible";
import { ChevronRight } from "lucide-react";
import { cx } from "../../lib/cx";

interface CardProps extends Omit<HTMLAttributes<HTMLDivElement>, "title"> {
  // The card's heading, printed in its header band.
  title: ReactNode;
  // What sits at the far edge of the header band: badges, a control, a fold
  // trigger. Absent on a card that only needs to say what it holds.
  headerTrailing?: ReactNode;
  // Whether the band responds to the pointer. A card whose band only names its
  // contents must not hover like a control, because nothing happens on a click.
  interactiveHeader?: boolean;
  // The element the body is rendered as. A plain card keeps the div; a foldout
  // card names the collapsible's content, because that is the element that
  // carries the `hidden` attribute when the card is closed.
  bodyAs?: ElementType;
  ref?: Ref<HTMLDivElement>;
  children: ReactNode;
}

// One card: a tinted header band closed by a hairline, with the card's contents
// in a body beneath it. Every group of items in a stack of the same kind is one
// of these, so the surface reads as a stack of one object rather than as a list
// with loose contents underneath it.
//
// The elevation follows the surface: the body sits at bg-1 and the band one step
// up at bg-2, so a card's heading separates from its own body.
//
// The card owns the body element, not just its contents: the body's padding and
// background belong to the card's anatomy, and a caller that supplied its own
// wrapper would be one forgotten class away from contents flush against the
// card's edges. A foldout card names its body element through `bodyAs` instead.
export function Card({
  title,
  headerTrailing,
  interactiveHeader = false,
  bodyAs: Body = "div",
  ref,
  children,
  className,
  ...rest
}: CardProps) {
  return (
    <div ref={ref} className={cx("card", className)} {...rest}>
      <div className={cx("card__head", interactiveHeader && "card__head--interactive")}>
        <div className="card__title">{title}</div>
        {headerTrailing && <div className="card__trailing">{headerTrailing}</div>}
      </div>
      <Body className="card__body">{children}</Body>
    </div>
  );
}

interface CollapsibleCardProps {
  // The card's heading, which is also the fold trigger.
  title: ReactNode;
  headerTrailing?: ReactNode;
  // Open on first render. Read once, when the card mounts.
  defaultOpen?: boolean;
  className?: string;
  children: ReactNode;
}

// A card that folds: the same anatomy, with the band's heading as the trigger and
// one caret that rotates rather than a glyph that swaps. A foldout is one element
// rather than a Radix root, a trigger, and a card composed by hand at every call
// site, so every fold on every surface opens with the same click.
//
// The trigger is a div carrying the button role rather than a real button,
// because the heading may hold a control of its own - an in-place rename field is
// an input, and an input inside a button is neither valid markup nor clickable
// without also folding the card. The keyboard handling a real button would give
// for free is stated below. This is the same arrangement the catalog's instance
// card and the pool inventory row already use for the same reason.
export function CollapsibleCard({
  title,
  headerTrailing,
  defaultOpen = true,
  className,
  children,
}: CollapsibleCardProps) {
  // A real button fires its click on Enter and Space; a div does not, so the
  // trigger's own role has to be honored here.
  const handleKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key !== "Enter" && event.key !== " ") return;
    event.preventDefault();
    event.currentTarget.click();
  };

  return (
    <Collapsible.Root asChild defaultOpen={defaultOpen}>
      <Card
        interactiveHeader
        bodyAs={Collapsible.Content}
        className={className}
        title={
          <Collapsible.Trigger asChild>
            <div
              className="card__trigger"
              role="button"
              tabIndex={0}
              onKeyDown={handleKeyDown}
            >
              <ChevronRight className="card__caret" size={13} />
              <span className="card__trigger-label">{title}</span>
            </div>
          </Collapsible.Trigger>
        }
        headerTrailing={headerTrailing}
      >
        {children}
      </Card>
    </Collapsible.Root>
  );
}
