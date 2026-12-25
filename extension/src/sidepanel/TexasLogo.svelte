<script lang="ts">
  interface Props {
    height?: number;
  }
  let { height = 26 }: Props = $props();
</script>

<div class="inline-flex items-center justify-center rounded-lg bg-white px-2 py-1 shadow-xs border border-slate-200/80 shrink-0">
  <img
    src="./texas-logo.png"
    alt="Texas Travel & Tourism"
    style={`height: ${height}px; width: auto;`}
    class="object-contain block select-none"
  />
</div>
