import type { ComponentType, ReactNode } from "react";
import { cx } from "../../lib/cx";

// Two shapes, two sizes, and a tone that picks its colour tokens. The shape says
// what kind of action it is: solid commits, ghost supports. The tone says which
// accent it carries. Everything else - padding, radius, type, hover - is fixed
// here, so a button looks the same in every surface.
type ButtonVariant = "solid" | "ghost";
type ButtonSize = "s" | "m";
type ButtonTone = "neutral" | "primary" | "info" | "danger" | "warning";

interface ButtonProps {
  children: ReactNode;
  onClick?: () => void;
  // solid: the committing action in a surface. ghost: a supporting one.
  variant?: ButtonVariant;
  size?: ButtonSize;
  // Which accent the button carries. Resolved to colour tokens in button.css.
  tone?: ButtonTone;
  disabled?: boolean;
  // Optional leading glyph, sized to the button.
  icon?: ComponentType<{ size?: number }>;
  type?: "button" | "submit";
  className?: string;
}

// The shared button. One component for every action in the app.
export function Button({
  children,
  onClick,
  variant = "solid",
  size = "m",
  tone = "neutral",
  disabled = false,
  icon: Icon,
  type = "button",
  className,
}: ButtonProps) {
  const glyphSize = size === "s" ? 10 : 12;

  return (
    <button
      type={type}
      className={cx(
        "button",
        `button--${variant}`,
        `button--${size}`,
        `button--tone-${tone}`,
        className,
      )}
      onClick={onClick}
      disabled={disabled}
    >
      {Icon && <Icon size={glyphSize} />}
      {children}
    </button>
  );
}
