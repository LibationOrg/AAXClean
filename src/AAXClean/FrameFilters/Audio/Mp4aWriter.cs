using Mpeg4Lib.Boxes;
using Mpeg4Lib.Util;
using System.Diagnostics;

namespace AAXClean.FrameFilters.Audio
{
	public class Mp4aWriter : IDisposable
	{
		public Stream OutputFile { get; }

		public readonly MoovBox Moov;

		private bool Closed;
		private bool Closing;

		private readonly long mdatStart;
		private readonly AudioTrackWriter AudioTrackWriter;
		private TextTrackWriter? TextTrackWriter;
		//1-based output sample numbers of sync samples, written to an stss box on Close.
		//ISO/IEC 23003-3 § H.1 requires enumerating USAC's independently decodable frames in
		//an stss box; without it, seeking demuxers that trust the sample table (notably
		//Apple's) decode from invalid entry points. The writer is codec-unaware: sync status
		//arrives per frame via AddFrame (from <see cref="FrameEntry.IsSyncSample"/>, made
		//accurate upstream by the chunk readers and audio filters) and is renumbered to this
		//file's samples so trimmed and split outputs stay correct.
		private readonly Lock lockObj = new();

		public Mp4aWriter(Stream outputFile, FtypBox ftyp, MoovBox moov)
		{
			ArgumentNullException.ThrowIfNull(outputFile, nameof(outputFile));
			ArgumentNullException.ThrowIfNull(ftyp, nameof(ftyp));
			ArgumentNullException.ThrowIfNull(moov, nameof(moov));
			if (!outputFile.CanWrite)
				throw new ArgumentException("The stream is not writable", nameof(outputFile));

			OutputFile = outputFile;
			Moov = MakeBlankMoov(moov);

			var audioSampleEntry = Moov.AudioTrack.Mdia.Minf.Stbl.Stsd.AudioSampleEntry
				?? throw new InvalidDataException($"Audio track's stsd box does not contain an {nameof(AudioSampleEntry)}");

			ftyp.Save(OutputFile);
			mdatStart = OutputFile.Position;

			//Placeholder mdat header
			OutputFile.WriteUInt32BE(0);
			OutputFile.WriteType("mdat");
			OutputFile.WriteInt64BE(0);
			AudioTrackWriter = new AudioTrackWriter(Moov.AudioTrack, audioSampleEntry);
		}

		public Mp4aWriter(Stream outputFile, FtypBox ftyp, MoovBox moov, byte[] ascBytes)
			: this(outputFile, ftyp, moov)
		{
			ArgumentNullException.ThrowIfNull(ascBytes, nameof(ascBytes));

			var audioSampleEntry = AudioTrackWriter.AudioSampleEntry;
			audioSampleEntry.Header.ChangeAtomName("mp4a");

			if (audioSampleEntry.Esds is EsdsBox esds)
				audioSampleEntry.Children.Remove(esds);

			if (audioSampleEntry.Dec3 is Dec3Box dec3)
				audioSampleEntry.Children.Remove(dec3);

			esds = EsdsBox.CreateEmpty(audioSampleEntry);

			var asc = esds.ES_Descriptor.DecoderConfig.AudioSpecificConfig;

			asc.AscBlob = ascBytes;
			if (asc.ChannelConfiguration > 2)
				throw new NotSupportedException($"Only supports maximum of 2-channel audio. (Channels={asc.ChannelConfiguration})");
			audioSampleEntry.ChannelCount = (ushort)asc.ChannelConfiguration;
			AudioTrackWriter.Timescale = (uint)asc.SamplingFrequency;
		}

		private (long mediaTime, long presentedSamples)? EditList;

		/// <summary>
		/// Present exactly <paramref name="presentedSamples"/> media samples starting
		/// <paramref name="mediaTime"/> samples into the media (both in media timescale units),
		/// via an edit list written on Close. Used by chapter splitting so a part can carry
		/// preceding sync-frame preroll and a trailing partial frame while playing back exactly
		/// the chapter's samples.
		/// </summary>
		public void SetEditList(long mediaTime, long presentedSamples)
			=> EditList = (mediaTime, presentedSamples);

		private void SetDurations()
		{
			ulong duration = AudioTrackWriter.TotalSamples;
			Moov.Mvhd.Duration = duration * Moov.Mvhd.Timescale / Moov.AudioTrack.Mdia.Mdhd.Timescale;
			AudioTrackWriter.AudioTrack.Mdia.Mdhd.Duration = duration;
			AudioTrackWriter.AudioTrack.Tkhd.Duration = Moov.Mvhd.Duration;
			TextTrackWriter?.TextTrack.Mdia.Mdhd.Duration = duration;
			TextTrackWriter?.TextTrack.Tkhd.Duration = Moov.Mvhd.Duration;
		}

		protected virtual void SaveMoov()
		{
			Moov.Save(OutputFile);
		}

		public void Close()
		{
			lock (lockObj)
			{
				if (Closing) return;
				Closing = true;
			}

			if (Closed || !OutputFile.CanWrite || !OutputFile.CanSeek || AudioTrackWriter.FrameCount == 0)
				return;

			long mdatEnd = OutputFile.Position;
			long mdatSize = mdatEnd - mdatStart;

			OutputFile.Position = mdatStart;

			if (mdatSize <= uint.MaxValue)
				OutputFile.WriteUInt32BE((uint)mdatSize);
			else
			{
				OutputFile.WriteUInt32BE(1);
			}
			OutputFile.WriteType("mdat");

			if (mdatSize > uint.MaxValue)
				OutputFile.WriteInt64BE(mdatSize);

			OutputFile.Position = mdatEnd;

			TextTrackWriter?.CompleteAdding();
			AudioTrackWriter.CompleteAdding();
			SetDurations();

			if (EditList is (long mediaTime, long presentedSamples))
			{
				//The presentation cannot exceed the media actually written.
				long mediaDuration = (long)AudioTrackWriter.TotalSamples;
				mediaTime = Math.Min(mediaTime, mediaDuration);
				presentedSamples = Math.Min(presentedSamples, mediaDuration - mediaTime);

				//segment_duration is in movie (mvhd) timescale; media_time in media (mdhd) timescale.
				ulong segmentDuration = (ulong)((decimal)presentedSamples * Moov.Mvhd.Timescale / Moov.AudioTrack.Mdia.Mdhd.Timescale);

				EdtsBox edts = Moov.AudioTrack.Edts ?? EdtsBox.CreateBlank(Moov.AudioTrack);
				ElstBox elst = edts.Elst ?? ElstBox.CreateBlank(edts);
				elst.Entries.Clear();
				elst.Entries.Add(new ElstBox.EditEntry(segmentDuration, mediaTime));
				elst.UpdateVersion();

				//With an edit list, the track and movie durations are the presented duration.
				Moov.AudioTrack.Tkhd.Duration = segmentDuration;
				Moov.Mvhd.Duration = segmentDuration;
			}

			SaveMoov();
			Closed = true;
		}

		public void WriteChapter(ChapterEntry entry)
		{
			if (Moov.TextTrack is not { } ttrak) return;
			TextTrackWriter ??= new TextTrackWriter(ttrak, AudioTrackWriter.Timescale);
			TextTrackWriter.AddChapter(entry, OutputFile.Position);
			OutputFile.Write(entry.FrameData.Span);
		}

		public void RemoveTextTrack()
		{
			if (Moov.TextTrack is null || !Moov.Children.Remove(Moov.TextTrack))
				return;

			uint trackNum = 1;
			Dictionary<uint, uint> trackRemap = [];
			foreach (var t in Moov.GetChildren<TrakBox>().OrderBy(t => t.Tkhd.TrackID))
			{
				trackRemap[t.Tkhd.TrackID] = trackNum;
				t.Tkhd.TrackID = trackNum++;
			}

			Moov.Mvhd.NextTrackID = trackNum;

			foreach (var track in Moov.GetChildren<TrakBox>().Select(c => c.GetChild<TrefBox>()).OfType<TrefBox>())
			{
				foreach (var tref in track.References.ToArray())
				{
					if (tref.Header.Type == "chap")
					{
						track.References.Remove(tref);
						continue;
					}

					//Update track id to remapped values
					foreach (var tid in tref.TrackIds.Order().ToArray())
					{
						if (!trackRemap.TryGetValue(tid, out var remap))
							tref.TrackIds.Remove(tid);
						else if (remap != tid)
						{
							tref.TrackIds.Remove(tid);
							tref.TrackIds.Add(remap);
						}
					}

					if (tref.TrackIds.Count == 0)
						track.References.Remove(tref);
				}

				if (track.References.Count == 0)
					track.Parent!.Children.Remove(track);
			}
		}

		public void AddFrame(Span<byte> frame, bool newChunk, uint frameDelta)
			=> AddFrame(frame, newChunk, frameDelta, sourceIsSync: null);

		public void AddFrame(Span<byte> frame, bool newChunk, uint frameDelta, bool? sourceIsSync)
		{
			lock (lockObj)
			{
				if (Closing) return;

				if (newChunk)
				{
					AudioTrackWriter.AddnewChunk(OutputFile.Position);
				}

				AudioTrackWriter.AddFrame(frame.Length, frameDelta, sourceIsSync == true);
			}

			OutputFile.Write(frame);
		}

		private static MoovBox MakeBlankMoov(MoovBox moov)
		{
			SttsBox? t1 = null;
			StscBox? t2 = null;
			IStszBox? t3 = null;
			IChunkOffsets? t4 = null;

			if (moov.TextTrack is not null)
			{
				t1 = moov.TextTrack.Mdia.Minf.Stbl.Stts;
				t2 = moov.TextTrack.Mdia.Minf.Stbl.Stsc;
				t3 = moov.TextTrack.Mdia.Minf.Stbl.Stsz;
				t4 = moov.TextTrack.Mdia.Minf.Stbl.COBox;

				moov.TextTrack.Mdia.Minf.Stbl.Children.Remove(t1);
				moov.TextTrack.Mdia.Minf.Stbl.Children.Remove(t2);
				if (t3 is not null)
					moov.TextTrack.Mdia.Minf.Stbl.Children.Remove(t3);
				moov.TextTrack.Mdia.Minf.Stbl.Children.Remove(t4);
			}

			SttsBox a1 = moov.AudioTrack.Mdia.Minf.Stbl.Stts;
			StscBox a2 = moov.AudioTrack.Mdia.Minf.Stbl.Stsc;
			IStszBox? a3 = moov.AudioTrack.Mdia.Minf.Stbl.Stsz;
			IChunkOffsets a4 = moov.AudioTrack.Mdia.Minf.Stbl.COBox;
			//A source stss enumerates the source's sample numbers, which are meaningless in the
			//new file. Remove it from the blank moov; Close() writes a freshly derived one.
			StssBox? a5 = moov.AudioTrack.Mdia.Minf.Stbl.Stss;
			//Likewise a source edit list describes the source's presentation, not this file's.
			EdtsBox? a6 = moov.AudioTrack.Edts;

			moov.AudioTrack.Mdia.Minf.Stbl.Children.Remove(a1);
			moov.AudioTrack.Mdia.Minf.Stbl.Children.Remove(a2);
			if (a3 is not null)
				moov.AudioTrack.Mdia.Minf.Stbl.Children.Remove(a3);
			moov.AudioTrack.Mdia.Minf.Stbl.Children.Remove(a4);
			if (a5 is not null)
				moov.AudioTrack.Mdia.Minf.Stbl.Children.Remove(a5);
			if (a6 is not null)
				moov.AudioTrack.Children.Remove(a6);

			MvexBox? mvex = moov.GetChild<MvexBox>();
			if (mvex is not null)
				moov.Children.Remove(mvex);

			MemoryStream ms = new();

			moov.Save(ms);

			if (mvex is not null)
				moov.Children.Add(mvex);

			moov.AudioTrack.Mdia.Minf.Stbl.Children.Add(a1);
			moov.AudioTrack.Mdia.Minf.Stbl.Children.Add(a2);
			if (a3 is not null)
				moov.AudioTrack.Mdia.Minf.Stbl.Children.Add(a3);
			moov.AudioTrack.Mdia.Minf.Stbl.Children.Add(a4);
			if (a5 is not null)
				moov.AudioTrack.Mdia.Minf.Stbl.Children.Add(a5);
			if (a6 is not null)
				moov.AudioTrack.Children.Add(a6);

			if (moov.TextTrack is not null)
			{
				if (t1 is not null)
					moov.TextTrack.Mdia.Minf.Stbl.Children.Add(t1);
				if (t2 is not null)
					moov.TextTrack.Mdia.Minf.Stbl.Children.Add(t2);
				if (t3 is not null)
					moov.TextTrack.Mdia.Minf.Stbl.Children.Add(t3);
				if (t4 is not null)
					moov.TextTrack.Mdia.Minf.Stbl.Children.Add(t4);
			}

			ms.Position = 0;

			MoovBox newMoov = BoxFactory.CreateBox<MoovBox>(ms, null);

			// Create chunk offset and sample size boxes when closing the file
			// so we know whether to create stco/co64 and stsz/stz2
			SttsBox.CreateBlank(newMoov.AudioTrack.Mdia.Minf.Stbl);
			StscBox.CreateBlank(newMoov.AudioTrack.Mdia.Minf.Stbl);

			newMoov.AudioTrack.Mdia.Mdhd.CreationTime = newMoov.AudioTrack.Mdia.Mdhd.ModificationTime = DateTimeOffset.UtcNow;

			if (newMoov.TextTrack is not null)
			{
				SttsBox.CreateBlank(newMoov.TextTrack.Mdia.Minf.Stbl);
				StscBox.CreateBlank(newMoov.TextTrack.Mdia.Minf.Stbl);

				newMoov.TextTrack.Mdia.Mdhd.CreationTime = newMoov.TextTrack.Mdia.Mdhd.ModificationTime = newMoov.AudioTrack.Mdia.Mdhd.CreationTime;
			}

			return newMoov;
		}

		#region IDisposable
		private bool disposed = false;
		public void Dispose()
		{
			Dispose(disposing: true);
			GC.SuppressFinalize(this);
		}

		~Mp4aWriter()
		{
			Dispose(disposing: false);
		}

		private void Dispose(bool disposing)
		{
			if (disposing && !disposed)
			{
				Close();
				AudioTrackWriter.Dispose();
				TextTrackWriter?.Dispose();
				disposed = true;
			}
		}
		#endregion
	}
}
