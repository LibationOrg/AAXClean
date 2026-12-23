using Mpeg4Lib;
using Mpeg4Lib.Boxes;
using System.Diagnostics;

namespace AAXClean.FrameFilters.Audio
{
	internal class AudioTrackWriter : IDisposable
	{
		public ulong TotalSamples => BitrateTabulator.TotalSamples;
		public int FrameCount => AudioSampleSizes.Count;
		public TrakBox AudioTrack { get; }
		public AudioSampleEntry AudioSampleEntry { get; }

		private PackedIntList<uint> AudioSampleSizes { get; } = new(10, 100_000);
		private BitrateTabulator BitrateTabulator { get; }
		private ChunkOffsetList AudioChunks { get; } = new();
		private List<uint> SyncSamples { get; } = new();
		private SttsBox Stts { get; }
		private StscBox Stsc { get; }
		private StblBox Stbl { get; }
		public AudioTrackWriter(TrakBox audioTrack,  AudioSampleEntry audioSampleEntry)
		{
			ArgumentNullException.ThrowIfNull(audioTrack, nameof(audioTrack));
			ArgumentNullException.ThrowIfNull(audioSampleEntry, nameof(audioSampleEntry));
			AudioTrack = audioTrack;
			AudioSampleEntry = audioSampleEntry;
			Stbl = AudioTrack.Mdia.Minf.Stbl;
			Stts = Stbl.Stts;
			Stsc = Stbl.Stsc;
			BitrateTabulator = new BitrateTabulator(TimeSpan.FromSeconds(1)) { SampleRate = AudioSampleEntry.SampleRate };
		}

		private long LastSamplesPerChunk = -1;
		private uint SamplesPerChunk = 0;
		private uint CurrentChunk = 0;
		private uint CurrentFrameDuration;
		private uint FrameDurationCount;

		public void AddnewChunk(long chunkOffset)
		{
			AudioChunks.Add(chunkOffset);

			if (SamplesPerChunk > 0 && SamplesPerChunk != LastSamplesPerChunk)
			{
				Stsc.Samples.Add(new StscBox.StscChunkEntry(CurrentChunk, SamplesPerChunk, 1));
				LastSamplesPerChunk = SamplesPerChunk;
			}
			SamplesPerChunk = 0;
			CurrentChunk++;
		}

		public uint Timescale
		{
			get => AudioTrack.Mdia.Mdhd.Timescale;
			set
			{
				Debug.Assert(value <= ushort.MaxValue);
				AudioSampleEntry.SampleRate = (ushort)value;
				BitrateTabulator.SampleRate = (int)value;
				AudioTrack.Mdia.Mdhd.Timescale = value;
			}
		}

		public void AddFrame(int frameSize, uint frameDelta, bool sourceIsSync)
		{
			//Sample numbers are 1-based.
			if (sourceIsSync)
				SyncSamples.Add((uint)AudioSampleSizes.Count + 1);

			AudioSampleSizes.Add((uint)frameSize);

			if (CurrentFrameDuration == 0)
			{
				CurrentFrameDuration = frameDelta;
			}
			else if (CurrentFrameDuration != frameDelta)
			{
				Stts.Samples.Add(new SttsBox.SampleEntry(FrameDurationCount, CurrentFrameDuration));
				FrameDurationCount = 0;
				CurrentFrameDuration = frameDelta;
			}

			FrameDurationCount++;
			SamplesPerChunk++;
			BitrateTabulator.AddFrame(frameSize, frameDelta);
		}

		public void CompleteAdding()
		{
			Stsc.Samples.Add(new StscBox.StscChunkEntry(CurrentChunk, SamplesPerChunk, 1));
			Stts.Samples.Add(new SttsBox.SampleEntry(FrameDurationCount, CurrentFrameDuration));
			FrameDurationCount = 0;

			Debug.Assert(AudioSampleSizes.Count == Stts.Samples.Sum(s => s.FrameCount));

			//Only samples that are genuinely independent are listed; a first sample that is not
			//an entry point is deliberately NOT added (decoders begin decoding at sample 1
			//regardless, and listing it would falsely label a dependent frame as sync).
			//When every sample is sync (e.g. AAC-LC from a fragmented source whose sample flags
			//mark all frames independent), the box is omitted: an absent stss already means
			//"all samples are sync" per ISO/IEC 14496-12, and a full enumeration is pure bloat.
			if (SyncSamples.Count > 0 && SyncSamples.Count < AudioSampleSizes.Count)
				StssBox.CreateBlank(Stbl).SampleNumbers.AddRange(SyncSamples);

			StszBox.Create(Stbl, AudioSampleSizes);
			IChunkOffsets.Create(Stbl, AudioChunks);
			AddBitrateToFile();
		}

		private void AddBitrateToFile()
		{
			if (Stbl.Stsd.AudioSampleEntry is not { } ase)
				return;
			if (ase.GetChild<BtrtBox>() is not { } btrt)
				btrt = BtrtBox.Create(0, 0, 0, ase);

			btrt.AvgBitrate = (uint)BitrateTabulator.AverageBitrate;
			btrt.MaxBitrate = (uint)BitrateTabulator.MaxBitrate;

			if (ase.Esds is EsdsBox esds)
			{
				esds.ES_Descriptor.DecoderConfig.MaxBitrate = btrt.MaxBitrate;
				esds.ES_Descriptor.DecoderConfig.AverageBitrate = btrt.AvgBitrate;
			}
		}

		public void Dispose()
		{
			Stsc.Samples.Clear();
			AudioChunks.Clear();
			AudioSampleSizes.Clear();
			SyncSamples.Clear();
			AudioTrack.Dispose();
		}
	}
}
