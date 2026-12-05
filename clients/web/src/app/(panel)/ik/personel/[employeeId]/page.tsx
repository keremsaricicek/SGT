import { EmployeeDetailPage } from "@/features/hr";

export default async function Page({ params }: { params: Promise<{ employeeId: string }> }) {
  const { employeeId } = await params;
  return <EmployeeDetailPage employeeId={decodeURIComponent(employeeId)} />;
}
