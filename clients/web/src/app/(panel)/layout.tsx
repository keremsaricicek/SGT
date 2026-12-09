import type { ReactNode } from "react";
import { NotificationBell } from "@/features/notifications";
import { PanelProviders } from "@/shared/app/PanelProviders";

export default function PanelLayout({ children }: { children: ReactNode }) {
  return <PanelProviders topbar={<NotificationBell />}>{children}</PanelProviders>;
}
