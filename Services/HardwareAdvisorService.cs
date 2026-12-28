using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace LocalPrivateAIChat.Services;

public sealed record HardwareSnapshot(
    bool HasDedicatedGpu,
    bool VulkanBackendAvailable,
    string GpuName,
    long TotalDedicatedVramBytes,
    long AvailableDedicatedVramBytes,
    string VramDetectionSource,
    long TotalRamBytes,
    long AvailableRamBytes)
{
    public double TotalVramGb => Math.Round(TotalDedicatedVramBytes / (1024d * 1024d * 1024d), 2);
    public double AvailableVramGb => Math.Round(AvailableDedicatedVramBytes / (1024d * 1024d * 1024d), 2);
    public double TotalRamGb => Math.Round(TotalRamBytes / (1024d * 1024d * 1024d), 2);
    public double AvailableRamGb => Math.Round(AvailableRamBytes / (1024d * 1024d * 1024d), 2);
}

public sealed record ModelHardwarePlan(
    string ModelName,
    string ModelPath,
    long ModelSizeBytes,
    double ModelSizeGb,
    double EstimatedRequiredGb,
    string ExecutionMode,       // "gpu" | "hybrid" | "cpu"
    int GpuLayers,              // 99 (full GPU), 1..L-1 (hybrid), 0 (CPU RAM)
    int EstimatedTotalLayers,
    int RecommendedContextSize,
    bool UseQuantizedKvCache,
    bool MemoryWarning,
    string Label,
    string Reason,
    HardwareSnapshot Hardware);

public sealed record ModelArchitectureProfile(
    int EstimatedLayers,
    int NativeMaxContext,
    long KvBytesPer1kTokens);

public sealed class HardwareAdvisorService
{
    private const long Mb = 1024L * 1024L;
    private const long Gb = 1024L * 1024L * 1024L;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    public HardwareSnapshot DetectHardware()
    {
        var (totalRam, availRam) = GetSystemRamBytes();
        bool vulkanAvailable = File.Exists(Path.Combine(AppContext.BaseDirectory, "engine", "ggml-vulkan.dll"));

        // Tier 1: NVIDIA nvidia-smi (most accurate live free + total dedicated VRAM)
        if (TryDetectNvidiaSmi(out var nvName, out var nvTotal, out var nvFree) && nvTotal >= 1 * Gb)
        {
            return new HardwareSnapshot(
                HasDedicatedGpu: true,
                VulkanBackendAvailable: vulkanAvailable,
                GpuName: nvName,
                TotalDedicatedVramBytes: nvTotal,
                AvailableDedicatedVramBytes: Math.Clamp(nvFree, 0, nvTotal),
                VramDetectionSource: "nvidia-smi",
                TotalRamBytes: totalRam,
                AvailableRamBytes: availRam);
        }

        // Tier 2: Windows Registry 64-bit qwMemorySize (handles >4GB AMD/Intel/NVIDIA GPUs) + live GPU perf counters
        if (OperatingSystem.IsWindows() && TryDetectWindowsDedicatedGpu(out var winName, out var winTotal, out var winFree, out var source))
        {
            bool isDedicated = winTotal >= 1 * Gb && !IsSoftwareOrVirtualAdapter(winName);
            return new HardwareSnapshot(
                HasDedicatedGpu: isDedicated,
                VulkanBackendAvailable: vulkanAvailable,
                GpuName: winName,
                TotalDedicatedVramBytes: isDedicated ? winTotal : 0,
                AvailableDedicatedVramBytes: isDedicated ? Math.Clamp(winFree, 0, winTotal) : 0,
                VramDetectionSource: source,
                TotalRamBytes: totalRam,
                AvailableRamBytes: availRam);
        }

        return new HardwareSnapshot(
            HasDedicatedGpu: false,
            VulkanBackendAvailable: vulkanAvailable,
            GpuName: "None / Integrated Graphics",
            TotalDedicatedVramBytes: 0,
            AvailableDedicatedVramBytes: 0,
            VramDetectionSource: "none",
            TotalRamBytes: totalRam,
            AvailableRamBytes: availRam);
    }

    public HardwareSnapshot CreateRecommendationHardware(HardwareSnapshot actual)
    {
        // When ranking which models to recommend for download on the user's PC,
        // browsers/desktop apps temporarily cache VRAM/RAM that Windows evicts when an AI model loads.
        // Use the larger of live free memory or 85% of dedicated VRAM / 75% of total RAM so a 6 GB GPU
        // accurately recommends 6 GB-class models instead of downgrading to TinyLlama.
        long effectiveVram = actual.HasDedicatedGpu
            ? Math.Max(actual.AvailableDedicatedVramBytes, (long)(actual.TotalDedicatedVramBytes * 0.85))
            : 0;
        long effectiveRam = Math.Max(actual.AvailableRamBytes, (long)(actual.TotalRamBytes * 0.75));

        return actual with
        {
            AvailableDedicatedVramBytes = Math.Clamp(effectiveVram, 0, actual.TotalDedicatedVramBytes),
            AvailableRamBytes = Math.Clamp(effectiveRam, 0, actual.TotalRamBytes)
        };
    }

    public ModelHardwarePlan ComputeOptimalPlan(string modelPathOrName, long? overrideSizeBytes = null, HardwareSnapshot? overrideHardware = null)
    {
        var hw = overrideHardware ?? DetectHardware();
        var fileName = Path.GetFileName(modelPathOrName ?? string.Empty);

        long modelBytes = overrideSizeBytes ?? 0;
        if (modelBytes <= 0 && !string.IsNullOrWhiteSpace(modelPathOrName) && File.Exists(modelPathOrName))
        {
            modelBytes = new FileInfo(modelPathOrName).Length;
        }
        if (modelBytes <= 0)
        {
            modelBytes = EstimateKnownModelSizeBytes(fileName);
        }

        var profile = ResolveModelProfile(fileName, modelBytes);
        double modelGb = Math.Round(modelBytes / (double)Gb, 2);

        // Compute buffers & runtime scratchpad (Vulkan/CPU graph allocations, embeddings, logits)
        long computeScratch = Math.Clamp((long)(modelBytes * 0.10), 384 * Mb, 1024 * Mb);

        // Headroom reserves to keep Windows desktop, browser, and GPU driver completely stable
        long vramReserve = Math.Clamp((long)(hw.TotalDedicatedVramBytes * 0.08), 512 * Mb, 1536 * Mb);
        long usableVram = Math.Max(0, hw.AvailableDedicatedVramBytes - vramReserve);

        long ramReserve = Math.Clamp((long)(hw.TotalRamBytes * 0.12), (long)(1.5 * Gb), 4L * Gb);
        long usableRam = Math.Max(0, hw.AvailableRamBytes - ramReserve);

        // Build candidate context ladder constrained by model native context.
        // Note: llama-server runs with --parallel 1 so 100% of ctx is available to the active request
        // (needed for Knowledge Base / document-augmented prompts which can easily reach 4K-10K tokens).
        var contextLadder = new[] { 12288, 8192, 6144, 4096, 2048 }
            .Where(c => c <= profile.NativeMaxContext)
            .Distinct()
            .ToArray();
        if (contextLadder.Length == 0)
        {
            contextLadder = new[] { Math.Min(2048, profile.NativeMaxContext) };
        }

        long KvBytes(int ctx, bool quantizedOnGpu)
        {
            double multiplier = quantizedOnGpu ? 0.55 : 1.0;
            return (long)((ctx / 1024.0) * profile.KvBytesPer1kTokens * multiplier);
        }

        // =====================================================================
        // PRIORITY 1: FULL DEDICATED GPU (fastest — 100% of layers in VRAM)
        // =====================================================================
        if (hw.HasDedicatedGpu && hw.VulkanBackendAvailable)
        {
            foreach (var ctx in contextLadder)
            {
                long requiredVram = modelBytes + KvBytes(ctx, quantizedOnGpu: true) + computeScratch;
                if (usableVram >= requiredVram)
                {
                    double reqGb = Math.Round(requiredVram / (double)Gb, 2);
                    return new ModelHardwarePlan(
                        ModelName: fileName,
                        ModelPath: modelPathOrName ?? "",
                        ModelSizeBytes: modelBytes,
                        ModelSizeGb: modelGb,
                        EstimatedRequiredGb: reqGb,
                        ExecutionMode: "gpu",
                        GpuLayers: 99,
                        EstimatedTotalLayers: profile.EstimatedLayers,
                        RecommendedContextSize: ctx,
                        UseQuantizedKvCache: true,
                        MemoryWarning: false,
                        Label: $"GPU ({hw.AvailableVramGb:0.0} GB VRAM free)",
                        Reason: $"1st Priority GPU: {fileName} (~{modelGb:0.##} GB, est. {reqGb:0.##} GB total with {ctx} ctx) fits fully in available dedicated VRAM ({hw.AvailableVramGb:0.##} GB free on {hw.GpuName}).",
                        Hardware: hw);
                }
            }
        }

        // =====================================================================
        // PRIORITY 2: HYBRID DEDICATED GPU + SYSTEM RAM (partial layer offload)
        // =====================================================================
        if (hw.HasDedicatedGpu && hw.VulkanBackendAvailable && usableVram >= 1 * Gb)
        {
            double bytesPerLayer = modelBytes / (double)Math.Max(1, profile.EstimatedLayers);
            int minMeaningfulLayers = Math.Max(2, (int)Math.Ceiling(profile.EstimatedLayers * 0.15));

            foreach (var ctx in contextLadder)
            {
                long kvGpu = KvBytes(ctx, quantizedOnGpu: true);
                long baseGpuOverhead = computeScratch + (long)(kvGpu * 0.65);
                long vramForLayers = usableVram - baseGpuOverhead;

                if (vramForLayers <= 0)
                    continue;

                // 92% safety factor for Vulkan allocator fragmentation
                int offloadLayers = (int)Math.Floor((vramForLayers * 0.92) / bytesPerLayer);
                offloadLayers = Math.Clamp(offloadLayers, 0, profile.EstimatedLayers - 1);

                if (offloadLayers < minMeaningfulLayers)
                    continue;

                long remainingWeightsForRam = Math.Max(0, modelBytes - (long)(offloadLayers * bytesPerLayer));
                long requiredRam = remainingWeightsForRam + (long)(computeScratch * 0.5) + (long)(kvGpu * 0.5);

                if (usableRam >= requiredRam)
                {
                    long totalEst = modelBytes + kvGpu + computeScratch;
                    double reqGb = Math.Round(totalEst / (double)Gb, 2);
                    int cpuLayers = Math.Max(1, profile.EstimatedLayers - offloadLayers);

                    return new ModelHardwarePlan(
                        ModelName: fileName,
                        ModelPath: modelPathOrName ?? "",
                        ModelSizeBytes: modelBytes,
                        ModelSizeGb: modelGb,
                        EstimatedRequiredGb: reqGb,
                        ExecutionMode: "hybrid",
                        GpuLayers: offloadLayers,
                        EstimatedTotalLayers: profile.EstimatedLayers,
                        RecommendedContextSize: ctx,
                        UseQuantizedKvCache: true,
                        MemoryWarning: false,
                        Label: $"Hybrid GPU+RAM ({offloadLayers}/{profile.EstimatedLayers} GPU layers)",
                        Reason: $"Hybrid GPU + RAM: Model + context (~{reqGb:0.##} GB total, {ctx} ctx) exceeds usable dedicated VRAM ({hw.AvailableVramGb:0.##} GB free on {hw.GpuName}), so {offloadLayers}/{profile.EstimatedLayers} layers run on GPU and {cpuLayers} layers run in system RAM ({hw.AvailableRamGb:0.##} GB free).",
                        Hardware: hw);
                }
            }
        }

        // =====================================================================
        // PRIORITY 3: SYSTEM RAM / CPU (when GPU unavailable or VRAM too tight)
        // =====================================================================
        foreach (var ctx in contextLadder)
        {
            long requiredRam = modelBytes + KvBytes(ctx, quantizedOnGpu: false) + computeScratch;
            if (usableRam >= requiredRam)
            {
                double reqGb = Math.Round(requiredRam / (double)Gb, 2);
                string gpuContext = hw.HasDedicatedGpu
                    ? $"remaining dedicated VRAM ({hw.AvailableVramGb:0.##} GB free on {hw.GpuName}) is insufficient for GPU offload"
                    : "no dedicated GPU with sufficient VRAM was detected";

                return new ModelHardwarePlan(
                    ModelName: fileName,
                    ModelPath: modelPathOrName ?? "",
                    ModelSizeBytes: modelBytes,
                    ModelSizeGb: modelGb,
                    EstimatedRequiredGb: reqGb,
                    ExecutionMode: "cpu",
                    GpuLayers: 0,
                    EstimatedTotalLayers: profile.EstimatedLayers,
                    RecommendedContextSize: ctx,
                    UseQuantizedKvCache: false,
                    MemoryWarning: false,
                    Label: $"CPU / RAM ({hw.AvailableRamGb:0.0} GB RAM free)",
                    Reason: $"Switched to System RAM (CPU): {gpuContext}. Running {fileName} (~{modelGb:0.##} GB) in available RAM ({hw.AvailableRamGb:0.##} GB free, ctx {ctx}).",
                    Hardware: hw);
            }
        }

        // =====================================================================
        // PRIORITY 4: LOW MEMORY FALLBACK (warn user, pick safest minimal setup)
        // =====================================================================
        int minCtx = contextLadder[^1];
        long minRequired = modelBytes + KvBytes(minCtx, quantizedOnGpu: false) + computeScratch;
        double minReqGb = Math.Round(minRequired / (double)Gb, 2);

        int emergencyGpuLayers = 0;
        if (hw.HasDedicatedGpu && hw.VulkanBackendAvailable && usableVram >= (long)(1.5 * Gb))
        {
            double bytesPerLayer = modelBytes / (double)Math.Max(1, profile.EstimatedLayers);
            emergencyGpuLayers = Math.Clamp(
                (int)Math.Floor(((usableVram - 768 * Mb) * 0.85) / bytesPerLayer),
                0,
                profile.EstimatedLayers - 1);
        }

        string fallbackMode = emergencyGpuLayers > 0 ? "hybrid" : "cpu";
        return new ModelHardwarePlan(
            ModelName: fileName,
            ModelPath: modelPathOrName ?? "",
            ModelSizeBytes: modelBytes,
            ModelSizeGb: modelGb,
            EstimatedRequiredGb: minReqGb,
            ExecutionMode: fallbackMode,
            GpuLayers: emergencyGpuLayers,
            EstimatedTotalLayers: profile.EstimatedLayers,
            RecommendedContextSize: minCtx,
            UseQuantizedKvCache: emergencyGpuLayers > 0,
            MemoryWarning: true,
            Label: $"Low Memory ({minReqGb:0.#} GB needed)",
            Reason: $"Warning: {fileName} needs ~{minReqGb:0.##} GB memory, which exceeds available VRAM ({hw.AvailableVramGb:0.##} GB) and RAM ({hw.AvailableRamGb:0.##} GB). Using lowest-memory fallback ({fallbackMode.ToUpperInvariant()}, ctx {minCtx}). Consider closing apps or choosing a lighter model.",
            Hardware: hw);
    }

    private static ModelArchitectureProfile ResolveModelProfile(string fileName, long modelBytes)
    {
        var lower = (fileName ?? string.Empty).ToLowerInvariant();

        if (lower.Contains("tinyllama"))
            return new ModelArchitectureProfile(EstimatedLayers: 22, NativeMaxContext: 2048, KvBytesPer1kTokens: 16 * Mb);

        if (lower.Contains("llama-3.2-3b") || lower.Contains("llama3.2-3b") || lower.Contains("llama-3.2"))
            return new ModelArchitectureProfile(EstimatedLayers: 28, NativeMaxContext: 16384, KvBytesPer1kTokens: 112 * Mb);

        if (lower.Contains("qwen3.6-35b") || lower.Contains("qwen-3.6-35b") || lower.Contains("35b-a3b"))
            return new ModelArchitectureProfile(EstimatedLayers: 40, NativeMaxContext: 16384, KvBytesPer1kTokens: 56 * Mb);

        if (lower.Contains("qwen2.5-0.5b") || lower.Contains("0.5b"))
            return new ModelArchitectureProfile(EstimatedLayers: 24, NativeMaxContext: 8192, KvBytesPer1kTokens: 14 * Mb);

        // Generic GGUF heuristic based on file size
        if (modelBytes < (long)(1.5 * Gb))
            return new ModelArchitectureProfile(EstimatedLayers: 24, NativeMaxContext: 4096, KvBytesPer1kTokens: 32 * Mb);
        if (modelBytes < 5 * Gb)
            return new ModelArchitectureProfile(EstimatedLayers: 32, NativeMaxContext: 8192, KvBytesPer1kTokens: 96 * Mb);
        if (modelBytes < 12 * Gb)
            return new ModelArchitectureProfile(EstimatedLayers: 40, NativeMaxContext: 8192, KvBytesPer1kTokens: 128 * Mb);

        return new ModelArchitectureProfile(EstimatedLayers: 48, NativeMaxContext: 8192, KvBytesPer1kTokens: 160 * Mb);
    }

    private static long EstimateKnownModelSizeBytes(string fileName)
    {
        var lower = (fileName ?? string.Empty).ToLowerInvariant();
        if (lower.Contains("qwen3.6-35b")) return 22_870_000_000L; // ~21.3 GB
        if (lower.Contains("llama-3.2-3b") && lower.Contains("q8_0")) return 3_670_000_000L; // ~3.42 GB
        if (lower.Contains("llama-3.2-3b")) return 2_168_981_094L; // ~2.02 GB
        if (lower.Contains("tinyllama")) return 574_619_648L; // ~548 MB
        return 2_150_000_000L;
    }

    private static (long totalBytes, long availBytes) GetSystemRamBytes()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
                if (GlobalMemoryStatusEx(ref mem))
                {
                    return ((long)mem.ullTotalPhys, (long)mem.ullAvailPhys);
                }
            }
        }
        catch { }

        var gcInfo = GC.GetGCMemoryInfo();
        long total = gcInfo.TotalAvailableMemoryBytes > 0 ? gcInfo.TotalAvailableMemoryBytes : 8L * Gb;
        return (total, (long)(total * 0.5));
    }

    private static bool TryDetectNvidiaSmi(out string gpuName, out long totalBytes, out long freeBytes)
    {
        gpuName = "";
        totalBytes = 0;
        freeBytes = 0;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "nvidia-smi",
                Arguments = "--query-gpu=name,memory.total,memory.free --format=csv,noheader,nounits",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null) return false;

            var output = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(1500) || proc.ExitCode != 0)
            {
                try { proc.Kill(true); } catch { }
                return false;
            }

            long bestFree = -1;
            long bestTotal = 0;
            string bestName = "";

            foreach (var rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = rawLine.Split(',');
                if (parts.Length < 3) continue;

                var name = parts[0].Trim();
                if (double.TryParse(parts[1].Trim(), System.Globalization.CultureInfo.InvariantCulture, out var totalMiB) &&
                    double.TryParse(parts[2].Trim(), System.Globalization.CultureInfo.InvariantCulture, out var freeMiB))
                {
                    long tBytes = (long)(totalMiB * Mb);
                    long fBytes = (long)(freeMiB * Mb);

                    if (fBytes > bestFree || (fBytes == bestFree && tBytes > bestTotal))
                    {
                        bestName = name;
                        bestTotal = tBytes;
                        bestFree = fBytes;
                    }
                }
            }

            if (bestTotal > 0)
            {
                // Add back any VRAM currently held by our own running llama-server.exe process
                // so switching/restarting models does not double-count our own engine's VRAM!
                long ownLlamaVramBytes = GetOwnLlamaServerNvidiaVramBytes();
                gpuName = bestName;
                totalBytes = bestTotal;
                freeBytes = Math.Clamp(bestFree + ownLlamaVramBytes, 0, bestTotal);
                return true;
            }
        }
        catch
        {
            // nvidia-smi not installed (AMD / Intel / CPU-only machine)
        }

        return false;
    }

    private static long GetOwnLlamaServerNvidiaVramBytes()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "nvidia-smi",
                Arguments = "--query-compute-apps=process_name,used_memory --format=csv,noheader,nounits",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null) return 0;

            var output = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(1000) || proc.ExitCode != 0)
            {
                try { proc.Kill(true); } catch { }
                return 0;
            }

            long totalOwnBytes = 0;
            foreach (var rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = rawLine.Split(',');
                if (parts.Length < 2) continue;
                var procName = parts[0].Trim();
                if (!procName.Contains("llama-server", StringComparison.OrdinalIgnoreCase)) continue;
                if (double.TryParse(parts[1].Trim(), System.Globalization.CultureInfo.InvariantCulture, out var usedMiB) && usedMiB > 0)
                {
                    totalOwnBytes += (long)(usedMiB * Mb);
                }
            }

            return totalOwnBytes;
        }
        catch
        {
            return 0;
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool TryDetectWindowsDedicatedGpu(out string gpuName, out long totalBytes, out long freeBytes, out string source)
    {
        gpuName = "";
        totalBytes = 0;
        freeBytes = 0;
        source = "windows-registry";

        try
        {
            // Read 64-bit HardwareInformation.qwMemorySize from display adapter registry keys
            // (unlike WMI Win32_VideoController.AdapterRAM which overflows at 4 GB!)
            const string classPath = @"SYSTEM\ControlSet001\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            using var classKey = Registry.LocalMachine.OpenSubKey(classPath);
            if (classKey != null)
            {
                foreach (var subName in classKey.GetSubKeyNames())
                {
                    if (!subName.All(char.IsDigit)) continue;

                    try
                    {
                        using var adapterKey = classKey.OpenSubKey(subName);
                        if (adapterKey == null) continue;

                        var desc = adapterKey.GetValue("DriverDesc")?.ToString()?.Trim() ?? "";
                        if (string.IsNullOrWhiteSpace(desc) || IsSoftwareOrVirtualAdapter(desc))
                            continue;

                        long memBytes = 0;
                        var qwVal = adapterKey.GetValue("HardwareInformation.qwMemorySize");
                        if (qwVal is long lVal && lVal > 0)
                        {
                            memBytes = lVal;
                        }
                        else if (qwVal is ulong ulVal && ulVal > 0)
                        {
                            memBytes = (long)Math.Min(ulVal, (ulong)long.MaxValue);
                        }
                        else if (qwVal is byte[] bytes && bytes.Length >= 8)
                        {
                            memBytes = BitConverter.ToInt64(bytes, 0);
                        }
                        else
                        {
                            var dwVal = adapterKey.GetValue("HardwareInformation.MemorySize");
                            if (dwVal is int iVal && iVal > 0) memBytes = (uint)iVal;
                            else if (dwVal is byte[] b4 && b4.Length >= 4) memBytes = BitConverter.ToUInt32(b4, 0);
                        }

                        if (memBytes > totalBytes)
                        {
                            totalBytes = memBytes;
                            gpuName = desc;
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }

        // Fallback to WMI Win32_VideoController if registry yielded nothing
        if (totalBytes <= 0)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT Name, AdapterRAM FROM Win32_VideoController");
                foreach (ManagementObject obj in searcher.Get())
                {
                    var name = obj["Name"]?.ToString()?.Trim() ?? "";
                    if (string.IsNullOrWhiteSpace(name) || IsSoftwareOrVirtualAdapter(name))
                        continue;

                    long ram = 0;
                    if (obj["AdapterRAM"] != null)
                    {
                        long.TryParse(obj["AdapterRAM"].ToString(), out ram);
                    }

                    if (ram > totalBytes)
                    {
                        totalBytes = ram;
                        gpuName = name;
                        source = "wmi-videocontroller";
                    }
                }
            }
            catch { }
        }

        if (totalBytes <= 0)
            return false;

        // Query live dedicated GPU memory usage via Windows GPU Adapter Memory performance counter
        long dedicatedUsed = GetWindowsDedicatedGpuUsageBytes();
        if (dedicatedUsed > 0 && dedicatedUsed < totalBytes)
        {
            freeBytes = totalBytes - dedicatedUsed;
            source += "+perf-counter";
        }
        else
        {
            // Conservative estimate if perf counter isn't available: assume 15% (min 512 MB) used by desktop compositor
            long estimatedUsed = Math.Max(512 * Mb, (long)(totalBytes * 0.15));
            freeBytes = Math.Max(0, totalBytes - estimatedUsed);
        }

        return true;
    }

    [SupportedOSPlatform("windows")]
    private static long GetWindowsDedicatedGpuUsageBytes()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT DedicatedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory");
            long maxDedicatedUsage = 0;
            foreach (ManagementObject obj in searcher.Get())
            {
                if (obj["DedicatedUsage"] != null &&
                    long.TryParse(obj["DedicatedUsage"].ToString(), out var usage) &&
                    usage > maxDedicatedUsage)
                {
                    maxDedicatedUsage = usage;
                }
            }
            return maxDedicatedUsage;
        }
        catch
        {
            return 0;
        }
    }

    private static bool IsSoftwareOrVirtualAdapter(string name)
    {
        var lower = (name ?? string.Empty).ToLowerInvariant();
        return lower.Contains("microsoft basic") ||
               lower.Contains("microsoft remote") ||
               lower.Contains("virtual") ||
               lower.Contains("citrix") ||
               lower.Contains("vmware") ||
               lower.Contains("parsec") ||
               lower.Contains("indirect display") ||
               lower.Contains("rdpdd");
    }
}
