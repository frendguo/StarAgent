# Felo API 响应结构（基于真实调用）

> 调用日期: 2026-03-16

## 通用响应包装

所有端点返回统一结构：
```json
{
  "status": 200,
  "code": "OK",
  "data": { ... },
  "request_id": "..."
}
```

## /v2/chat

```json
{
  "data": {
    "id": "string",
    "message_id": "string",
    "answer": "string (AI生成的答案)",
    "query_analysis": {
      "queries": ["string"]
    },
    "resources": [
      {
        "link": "string (URL)",
        "title": "string",
        "snippet": "string"
      }
    ]
  }
}
```

注意: answer 字段在 data 内，query_analysis.queries 是数组（非顶层 query_analysis）

## /v2/x/tweet/search

```json
{
  "data": {
    "tweets": [
      {
        "id": "string",
        "content": "string",
        "author": {
          "username": "string",
          "display_name": "string",
          "user_id": "string",
          "followers_count": 0,
          "blue_verified": false
        },
        "metrics": {
          "retweet_count": 0,
          "favorite_count": 0,
          "reply_count": 0,
          "quote_count": 0,
          "view_count": 0,
          "bookmark_count": 0
        },
        "url": "string",
        "lang": "string",
        "created_at": "string (datetime)"
      }
    ],
    "next_cursor": "string | null"
  }
}
```

## /v2/x/user/info

```json
{
  "data": {
    "users": [
      {
        "username": "string",
        "display_name": "string",
        "user_id": "string",
        "description": "string",
        "location": "string",
        "followers_count": 0,
        "following_count": 0,
        "tweet_count": 0,
        "blue_verified": false,
        "profile_image_url": "string",
        "created_at": "string (datetime)",
        "favorites_count": 0,
        "media_count": 0
      }
    ],
    "total": 1
  }
}
```

## /v2/x/user/tweets

同 /v2/x/tweet/search 结构（data.tweets 数组 + next_cursor）

## /v2/x/tweet/replies

```json
{
  "data": {
    "results": [
      {
        "replies": [
          {
            "id": "string",
            "content": "string",
            "author": { /* 同 tweet author */ },
            "metrics": { /* 同 tweet metrics */ },
            "url": "string",
            "created_at": "string"
          }
        ]
      }
    ]
  }
}
```

## /v2/web/extract

```json
{
  "data": {
    "mode": "markdown",
    "title": "string",
    "url": "string",
    "metadata": {},
    "content": "string (提取的内容)"
  }
}
```
