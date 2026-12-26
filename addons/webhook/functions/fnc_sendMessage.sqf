#include "script_component.hpp"

/* ----------------------------------------------------------------------------
Function: DiscordAPI_webhook_fnc_sendMessage
Description:
    Send a custom message to Discord using a webhook.

Parameters:
    _webhook_Sel - Webhook index <NUMBER>
    _content     - Message content <STRING>
    _user        - Override username <STRING>
    _avatar      - Override avatar URL <STRING>
    _tts         - Text-to-speech <BOOL>
    _file        - Path to file attachment <STRING>
    _embeds      - Array of embed configurations <ARRAY>
    _fields      - Array of fields for each embed <ARRAY>

Returns:
    Extension return <ARRAY>

Examples
    (begin example)
        [
          0,
          "Hello Discord!",
          "Arma 3 Server",
          "",
          false,
          "",
          [["Title", "Description"]],
          [[["Field1", "Value1", true]]]
        ] call DiscordAPI_webhook_fnc_sendMessage
    (end)

Author:
    Aaren
---------------------------------------------------------------------------- */
if (isNil{DiscordEmbedBuilder_Info}) exitWith {};

params [
  ["_webhook_Sel", DiscordMessageAPI_WebhookSel],
  ["_content",""],
  ["_user",""],
  ["_avatar",""],
  ["_tts",false],
  ["_file",""],
  ["_embeds",[]],
  ["_fields",[]]
];
TRACE_1("fnc_sendMessage",_this);

private _isV2 = "v2" in GVAR(ExtensionVersion);
private _url = DiscordEmbedBuilder_Info # 0 # _webhook_Sel;

//- For V1
if (!_isV2) exitWith {
  [
    "SendMessage",
    [
      [_url, 0], //- [Webhook, Mode],
      _content, //- Content
      _user, //- User name
      _avatar, //- Avatar
      _tts, //- TTS
      [str (toArray _file),""] select (_file == ""), //- UTF-32, //- File
      _embeds,
      _fields
    ]
  ] call FUNC(callExtension);
};

//- V2
//-- Header
private _header = toJSON createHashMapFromArray [
  ["Url", _url],
  ["HandlerType", 0],
  ["MessageID", ""]
];

//- Message 
private _embedsData = [];
private _message = createHashMapFromArray [
  ["Content", _content],  //- Content
  ["Username", _user],    //- User name
  ["Avatar_Url", _avatar],       //- Avatar
  ["Tts", _tts],   //- TTS
  ["File", _file],        //- File
  ["Embeds", _embedsData] //- embeds
];

//-- Create embeds
{
  private _embed= _x;
  _embed params [
    ["_title", "", [""]], ["_description", "", [""]], ["_color", "", [""]], ["_timestamp", false, [true]],

    ["_authorName", "", [""]], ["_authorUrl", "", [""]], ["_authorIconUrl", "", [""]],

    ["_imageUrl", "", [""]],

    ["_thumbnailUrl", "", [""]],

    ["_footerText", "", [""]], ["_footerIconUrl", "" , [""]]
  ];
  
  //-- Embeds
  private _authorData = [
    "Name",
    "Url",
    "Icon_url"
  ] createHashMapFromArray [_authorName, _authorUrl, _authorIconUrl];

  private _imageData = [
    "Url"
  ] createHashMapFromArray [_imageUrl];

  private _thumbnailData = [
    "Url"
  ] createHashMapFromArray [_thumbnailUrl];

  private _footerData = [
    "Text",
    "Icon_url"
  ] createHashMapFromArray [_footerText, _footerIconUrl];

  //- HashMap
  private _embedMap = [
    "title",
    "description",
    "color",
    "timestamp"
  ] createHashMapFromArray [_title, _description, _color, str _timestamp];

  _embedMap set ["author", _authorData];
  _embedMap set ["image", _imageData];
  _embedMap set ["thumbnail", _thumbnailData];
  _embedMap set ["footer", _footerData];

  //- Fields (Skip if field is empty)
  private _fieldsData = _fields param [_forEachIndex, [], [ [] ]];
  if (_fieldsData isNotEqualTo []) then
  {
    private _fieldList = _fieldsData apply {
      _x params [["_fieldName", "", [""]], ["_fieldValue", "", [""]], ["_fieldInline", false, [true]]];
      ["name", "value", "inline"] createHashMapFromArray [_fieldName, _fieldValue, _fieldInline]
    };
    //- Update fields
    _embedMap set ["fields", _fieldList];
  };

  TRACE_1("_embedsData",_embedMap);

  //- Push each embed
  _embedsData pushBack _embedMap;
} forEach _embeds;
_message set ["Embeds", _embedsData]; //- Update Embeds

[
  "SendMessage",
  [
    _header,
    toJSON _message
  ]
] call FUNC(callExtension);

/**********Embeds************
  0. Title -                                        "Title"
  1. Description -                                  "DESC"
  2. Color -                                        "000000"
  3. timestamp -                                    true
  4. AuthorName -                                   profileName
  5. AuthorUrl -                                    "https://steamcommunity.com/id/_connor"
  6. AuthorIconUrl -                                "https://steamcdn-a.akamaihd.net/steamcommunity/public/images/avatars/1e/1e3c83b65d6f34cc9708eae853e8bc9848865dd1_full.jpg"
  7. ImageUrl ["Http(s)://" OR "attachment://"] -   "https://arma3.com/assets/img/wallpapers/low/3/Arma%203%20Laws%20of%20War_wallpaper_1024x768.jpg"
  8. ThumbnailUrl -                                 "https://arma3.com/assets/img/wallpapers/1/9/arma3_white_plain_800x600.jpg"
  9. FooterText -                                   "This is the footer text"
  10. FooterIconUrl -                                "https://steamcdn-a.opskins.media/steamcommunity/public/images/apps/107410/3212af52faf994c558bd622cb0f360c1ef295a6b.jpg"

  //- Example
    [ //- Embeds
      [
        "Sent From Client",
        "ABABA"
      ]
    ],
    [ //- Fields for each Embed
      [
        ["W","E",true],
        ["2","VAL",true],
        ["","",false],
        ["3","VAL",true],
        ["4","VAL",true]
      ]
    ]
***************************/
