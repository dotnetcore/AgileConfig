import type { StatusBadgeStatus } from '@/components/StatusBadge';

/** Values of `ConfigListItem.editStatus`. */
export const EditStatus = {
  Add: 0,
  Edit: 1,
  Deleted: 2,
  Commit: 10,
} as const;

const badges: Record<number, { status: StatusBadgeStatus; labelId: string; rowClass?: string }> = {
  [EditStatus.Add]: { status: 'success', labelId: 'pages.configs.status.add', rowClass: 'rowAdd' },
  [EditStatus.Edit]: { status: 'warning', labelId: 'pages.configs.status.edit', rowClass: 'rowEdit' },
  [EditStatus.Deleted]: { status: 'error', labelId: 'pages.configs.status.delete', rowClass: 'rowDel' },
  [EditStatus.Commit]: { status: 'default', labelId: 'pages.configs.status.online' },
};

/** Badge tone, label and row marker of an edit status; the row bar uses the same tone as the badge. */
export function editStatusBadge(editStatus: number) {
  return badges[editStatus] ?? badges[EditStatus.Commit];
}
