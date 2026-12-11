// ReSharper disable InconsistentNaming
namespace YouTubeComments.Model;

public record CommentThreadListResponse<T>(
    string kind,
    string etag,
    string? nextPageToken,
    PageInfo pageInfo,
    T[] items
);

public record PageInfo(
    int totalResults,
    int resultsPerPage
);

public class CommentThread(
    string kind,
    string etag,
    string id,
    CommentThreadSnippet snippet
)
{
    public string kind { get; set; } = kind;
    public string etag { get; set; } = etag;
    public string id { get; set; } = id;
    public CommentThreadSnippet snippet { get; set; } = snippet;
    public Replies? replies { get; set; }
}

public record CommentThreadSnippet(
    string channelId,
    string videoId,
    Comment topLevelComment,
    bool canReply,
    int totalReplyCount,
    bool isPublic
);

public record CommentSnippet(
    string channelId,
    string videoId,
    string textDisplay,
    string textOriginal,
    string? parentId,
    string authorDisplayName,
    string authorProfileImageUrl,
    string authorChannelUrl,
    AuthorChannelId authorChannelId,
    bool canRate,
    string viewerRating,
    int likeCount,
    DateTime publishedAt,
    DateTime? updatedAt
);

public record AuthorChannelId(
    string value
);

public record Replies(
    Comment[] comments
);

public record Comment(
    string kind,
    string etag,
    string id,
    CommentSnippet snippet
);
