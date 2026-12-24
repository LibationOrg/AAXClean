using Mpeg4Lib.Collections;

namespace AAXClean;

internal class BitrateTabulator(TimeSpan maxRuntime)
{
	public required int SampleRate 
	{
		get;
		set
		{
			field = value;
			MinSamplesToAverage = (int)(field * maxRuntime.TotalSeconds);
		}
	}
	public double AverageBitrate => TotalSamples > 0 ? (double)TotalSize / TotalSamples * SampleRate * 8 : 0;
	public double MaxBitrate => maxRate * SampleRate * 8;
	public ulong TotalSamples { get; private set; }
	public long TotalSize { get; private set; }

	private long MinSamplesToAverage;
	private DropQueue<FrameInfo> SampleInfos { get; } = new();
	private uint SamplesInQueue;
	private long SizeInQueue;
	private double maxRate;

	public void AddFrame(int sampleBytes, uint numSamples)
	{
		TotalSize += sampleBytes;
		TotalSamples += numSamples;
		if (SamplesInQueue < MinSamplesToAverage)
		{
			SampleInfos.Add(new FrameInfo(sampleBytes, numSamples));
			SizeInQueue += sampleBytes;
			SamplesInQueue += numSamples;
		}
		else
		{
			var newFrame = new FrameInfo(sampleBytes, numSamples);
			var dropped = SampleInfos.PushFront(newFrame);
			SizeInQueue += newFrame.SizeInBytes - dropped.SizeInBytes;
			SamplesInQueue += newFrame.NumSamples;
			SamplesInQueue -= dropped.NumSamples;

			var newRate = (double)SizeInQueue / SamplesInQueue;
			if (newRate > maxRate)
				maxRate = newRate;
		}
	}
	private record struct FrameInfo(int SizeInBytes, uint NumSamples);
}
