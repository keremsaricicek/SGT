import { TabDetailPage } from "@/features/fb";

export default async function Page({ params }: { params: Promise<{ tabId: string }> }) {
  const { tabId } = await params;
  return <TabDetailPage tabId={decodeURIComponent(tabId)} />;
}
