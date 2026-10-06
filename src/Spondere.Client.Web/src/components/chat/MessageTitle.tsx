import { formatMessageTime } from "./formatTime";

interface MessageTitleProps {
  name: string;
  timestamp: string | null;
}

// Message title line: sender name + time ("Oct 6 15:31"). The time is omitted
// when the timestamp is missing or invalid.
export function MessageTitle({ name, timestamp }: MessageTitleProps) {
  const time = formatMessageTime(timestamp);

  return (
    <div className="chat-message-title">
      <span className="chat-message-name">{name}</span>
      {time && <span className="chat-message-time">{time}</span>}
    </div>
  );
}
