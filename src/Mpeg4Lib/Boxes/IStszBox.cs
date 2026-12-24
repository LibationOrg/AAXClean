namespace Mpeg4Lib.Boxes;

public interface IStszBox : IBox, IReadOnlyList<int>
{
	/// <summary>Sum of all sample sizes in the box</summary>
	long TotalSize { get; }

	/// <summary>
	/// Retrieves the frame sizes for <paramref name="numFrames"/> frames starting at <paramref name="firstFrameIndex"/>
	/// </summary>
	/// <param name="firstFrameIndex">The first frame to retrieve the size of</param>
	/// <param name="numFrames">The number of frames to retrieve sizes of</param>
	/// <returns>A tuple containing the size of each frame in an int[] and the total size of all the frames. </returns>
	(int[] frameSizes, int framesSizeTotal) GetFrameSizes(uint firstFrameIndex, uint numFrames)
	{
		int[] frameSizes = new int[numFrames];
		int framesSizeTotal = 0;

		for (uint i = 0; i < numFrames; i++)
		{
			frameSizes[i] = this[(int)(i + firstFrameIndex)];
			framesSizeTotal += frameSizes[i];
		}

		return (frameSizes, framesSizeTotal);
	}
}
