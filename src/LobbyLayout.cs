using System;

// Canvas coordinates, origin at top left. All rows use x, y, width, height.
internal static class LobbyLayout
{
    public const int Panel = 0, Title = 1, Status = 2, FirstMember = 3, Hint = 7, FirstButton = 8;

    // Keep a readable size on small displays and leave space above and below on wide ones.
    public static float Scale(float width, float height)
    {
        return Math.Max(.65f, Math.Min(width / 1280f, height / 760f));
    }

    public static float[,] Fit(float width, float height, int count)
    {
        bool split = width >= height * 1.32f && width >= 380f;
        float w = Math.Min(width * .94f, split ? 960f : 560f);
        float h = Math.Min(height * .93f, split ? 480f : 720f);
        float x = (width - w) / 2f, y = (height - h) / 2f;
        float inset = w * .055f;
        float left = x + inset;
        float column = split ? w * .45f : w - inset * 2f;
        float[,] boxes = new float[FirstButton + count,4];
        Put(boxes,Panel,x,y,w,h);
        bool compact = !split && h < 370f;
        Put(boxes,Title,left,y+h*(compact ? .02f : .05f),column,h*(split ? .11f : .065f));
        Put(boxes,Status,left,y+h*(split ? .17f : compact ? .09f : .12f),column,h*(split ? .08f : .05f));
        float step = h * (split ? .095f : compact ? .047f : .055f);
        for (int i=0; i<4; i++)
            Put(boxes,FirstMember+i,left,y+h*(split ? .30f : compact ? .15f : .19f)+step*i,column,step*.9f);
        Put(boxes,Hint,left,y+h*(split ? .71f : compact ? .34f : .415f),column,h*(split ? .235f : .115f));
        float buttonWidth = split ? w*.38f : column;
        float buttonStep = h*(split ? .16f : compact ? .10f : .08f);
        float top = y + h*(split ? .5f : compact ? .72f : .75f) - count*buttonStep/2f;
        for (int i=0; i<count; i++)
            Put(boxes,FirstButton+i,x+w-inset-buttonWidth,top+i*buttonStep,buttonWidth,buttonStep*.86f);
        return boxes;
    }

    private static void Put(float[,] boxes,int i,float x,float y,float w,float h)
    {
        boxes[i,0]=x;
        boxes[i,1]=y;
        boxes[i,2]=w;
        boxes[i,3]=h;
    }
}
